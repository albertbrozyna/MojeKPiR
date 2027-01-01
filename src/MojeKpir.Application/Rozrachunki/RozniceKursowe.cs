using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Application.KursyWalut;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

/// <summary>Różnice kursowe jako dane: od jakiego odchylenia kursu zastosowanego od średniego kursu NBP organ może żądać wyjaśnień.</summary>
public sealed record ZasadyRoznicKursowych(decimal ProgOdchyleniaProcent);

public static class RozniceKursoweRuleKeys
{
    public static readonly RuleKey<ZasadyRoznicKursowych> Zasady = new("pit.roznice_kursowe");
}

internal sealed class RozniceKursoweRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions => [new(RozniceKursoweRuleKeys.Zasady.Name, typeof(ZasadyRoznicKursowych), "PIT — różnice kursowe: próg odchylenia kursu", "%")];
}

public sealed record KryteriaRoznicKursowych(DateOnly? Od, DateOnly? Do, Guid? PlatnoscId, Guid? RozrachunekId, RodzajRoznicyKursowej? Rodzaj, bool Malejaco, int Pominiecie, int Limit);

public interface IRozniceKursoweRepository
{
    void Add(RoznicaKursowa roznica);

    Task<RoznicaKursowa?> GetAsync(RoznicaKursowaId id, CancellationToken cancellationToken);

    /// <summary>Obowiązujące różnice przypisania: niecofnięte i niebędące zapisem cofającym.</summary>
    Task<IReadOnlyList<RoznicaKursowa>> AktywneAsync(PlatnoscId platnoscId, RozrachunekId rozrachunekId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RoznicaKursowa>> SzukajAsync(KryteriaRoznicKursowych kryteria, CancellationToken cancellationToken);

    /// <summary>Płatności w walucie obcej z zakresu dat, przypisane do rozrachunków dokumentów.</summary>
    Task<IReadOnlyList<Platnosc>> PlatnosciWalutoweAsync(DateOnly od, DateOnly @do, int limit, CancellationToken cancellationToken);
}

/// <summary>Kurs dokumentu i część jego kwoty, która jest przychodem albo kosztem podatkowym.</summary>
public sealed record PodstawaRoznicKursowych(decimal Kurs, decimal Udzial);

/// <summary>Rejestr źródeł podstawy: nowy rodzaj dokumentu walutowego = nowa klasa zarejestrowana w DI. <c>null</c> — nie ten dokument albo bez wpływu na podatek.</summary>
public interface IPodstawaRoznicKursowych
{
    Task<PodstawaRoznicKursowych?> ZnajdzAsync(Guid dokumentId, CancellationToken cancellationToken);
}

/// <summary>Faktura: przychodem jest kwota bez VAT. Zaliczka nie jest przychodem, więc jej zapłata nie tworzy różnicy.</summary>
internal sealed class FakturyPodstawaRoznic(IFakturaRepository faktury, RejestrTypowDokumentow typy) : IPodstawaRoznicKursowych
{
    public async Task<PodstawaRoznicKursowych?> ZnajdzAsync(Guid dokumentId, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(dokumentId), cancellationToken).ConfigureAwait(false) is not { Status: StatusFaktury.Wystawiona, Kurs: { } kurs } f
            || typy.Znajdz(f.TypDokumentu) is not { CzyKsiegowany: true } || f.Rodzaj is not (RodzajFaktury.Podstawowa or RodzajFaktury.Koncowa))
        {
            return null;
        }

        var brutto = f.WartoscSprzedazy.Sum(s => s.Brutto);
        return brutto == 0m ? null : new PodstawaRoznicKursowych(kurs.Kurs, f.WartoscSprzedazy.Sum(s => s.Netto) / brutto);
    }
}

/// <summary>Zakup: kosztem jest kwota ujęta w kosztach dokumentu — bez odliczonego VAT i części, która kosztem nie jest.</summary>
internal sealed class ZakupyPodstawaRoznic(IDokumentZakupuRepository zakupy) : IPodstawaRoznicKursowych
{
    public async Task<PodstawaRoznicKursowych?> ZnajdzAsync(Guid dokumentId, CancellationToken cancellationToken) =>
        await zakupy.GetAsync(new DokumentZakupuId(dokumentId), cancellationToken).ConfigureAwait(false) is { Status: StatusDokumentuZakupu.Zatwierdzony, Kurs: { } kurs, KosztRazem: > 0m } d
        && kurs.NaZlote(d.BruttoRazem) is > 0m and var brutto
            ? new PodstawaRoznicKursowych(kurs.Kurs, d.KosztRazem!.Value / brutto)
            : null;
}

/// <summary>
/// Uzgadnia różnice kursowe z aktualnym przypisaniem płatności (ADR-088): dolicza brakującą część, a po cofnięciu wycofuje zapis z bufora albo odwraca ten, który jest w księdze.
/// Wielokrotne wywołanie nic nie zmienia.
/// </summary>
public sealed class RozliczanieRoznicKursowych(
    IRozrachunkiRepository rozrachunki, IRozniceKursoweRepository roznice, IEnumerable<IPodstawaRoznicKursowych> podstawy, IExchangeRateProvider kursy, IRuleSetResolver reguly,
    AutoksiegowanieDokumentow ksiegowanie, KsiegowanieKasowe kasowe, IIdGenerator ids, TimeProvider time)
{
    /// <summary>Kurs różnicy jest zapisany z sześcioma miejscami, a kurs NBP niektórych walut ma ich więcej.</summary>
    private const decimal DokladnoscKursu = 0.000001m;

    public async Task<Result<int>> UzgodnijAsync(PlatnoscId platnoscId, RozrachunekId rozrachunekId, CancellationToken ct)
    {
        if (await rozrachunki.PlatnoscAsync(platnoscId, ct).ConfigureAwait(false) is not { } p || p.Waluta == Faktura.WalutaKrajowa
            || await rozrachunki.RozrachunekAsync(rozrachunekId, ct).ConfigureAwait(false) is not { DokumentId: { } dokument } r)
        {
            return 0;
        }

        var podstawa = await PodstawaAsync(r, dokument, p.Data, ct).ConfigureAwait(false);
        if (podstawa.IsFailure)
        {
            return podstawa.Error;
        }

        var przypisano = (p.Alokacje.FirstOrDefault(a => a.RozrachunekId == rozrachunekId)?.Kwota ?? 0m) * (r.Splaca(p.Kierunek) ? 1 : -1);
        var aktywne = await roznice.AktywneAsync(platnoscId, rozrachunekId, ct).ConfigureAwait(false);
        var ujeto = aktywne.Sum(x => x.Przypisano);
        var zmian = 0;
        if (Math.Abs(ujeto) > Math.Abs(przypisano) || (podstawa.Value is { } nowaPodstawa && aktywne.Any(x => Math.Abs(x.KursDokumentu - nowaPodstawa.Kurs) >= DokladnoscKursu)))
        {
            foreach (var stara in aktywne)
            {
                await CofnijAsync(stara, ct).ConfigureAwait(false);
                zmian++;
            }

            ujeto = 0m;
        }

        if (przypisano == ujeto || podstawa.Value is not { } zasada)
        {
            return zmian;
        }

        var kurs = await KursAsync(p, ct).ConfigureAwait(false);
        var zasady = (await reguly.ForAsync(p.Data, ct).ConfigureAwait(false)).Get(RozniceKursoweRuleKeys.Zasady);
        if (kurs.IsFailure || zasady.IsFailure)
        {
            return kurs.IsFailure ? kurs.Error : zasady.Error;
        }

        var nowa = RoznicaKursowa.Nalicz(
            new RoznicaKursowaId(ids.NewId()), p.TenantId,
            new DaneRoznicyKursowej(
                p.Id, r.Id, dokument, r.Numer, r.Rodzaj, p.Data, p.Waluta, przypisano - ujeto, zasada.Udzial, zasada.Kurs, kurs.Value, zasady.Value.ProgOdchyleniaProcent),
            time.GetUtcNow());
        await DodajAsync(nowa, ct).ConfigureAwait(false);
        return zmian + 1;
    }

    private async Task CofnijAsync(RoznicaKursowa stara, CancellationToken ct)
    {
        if (stara.Kwota != 0m && await ksiegowanie.WycofajAsync(stara.Id.Value, RoznicaKursowaPostingRule.KodDla(stara.Rodzaj), ct).ConfigureAwait(false))
        {
            await DodajAsync(stara.Odwroc(new RoznicaKursowaId(ids.NewId()), time.GetUtcNow()), ct).ConfigureAwait(false);
        }
        else
        {
            stara.OznaczCofnieta();
        }
    }

    private async Task DodajAsync(RoznicaKursowa roznica, CancellationToken ct)
    {
        roznice.Add(roznica);
        if (roznica.Kwota != 0m)
        {
            await ksiegowanie.KsiegujAsync(RoznicaKursowaPostingRule.Dokument(roznica), ct).ConfigureAwait(false);
        }
    }

    /// <summary>Przy metodzie kasowej przychód ma kurs sprzed dnia zapłaty (art. 11a ust. 1), więc różnica powstaje tylko od kursu faktycznego albo zapłaty po terminie z art. 14c ust. 2.</summary>
    private async Task<Result<PodstawaRoznicKursowych?>> PodstawaAsync(Rozrachunek r, Guid dokument, DateOnly zaplata, CancellationToken ct)
    {
        var podstawa = await PodstawaDokumentuAsync(dokument, ct).ConfigureAwait(false);
        if (podstawa is null || await kasowe.DzienPrzychoduAsync(r, zaplata, ct).ConfigureAwait(false) is not { } dzien)
        {
            return Result<PodstawaRoznicKursowych?>.Success(podstawa);
        }

        var kurs = await kursy.OstatniPrzedDniemAsync(r.Waluta, dzien, null, ct).ConfigureAwait(false);
        return kurs.IsFailure ? kurs.Error : Result<PodstawaRoznicKursowych?>.Success(podstawa with { Kurs = kurs.Value.Kurs });
    }

    private async Task<PodstawaRoznicKursowych?> PodstawaDokumentuAsync(Guid dokument, CancellationToken ct)
    {
        foreach (var zrodlo in podstawy)
        {
            if (await zrodlo.ZnajdzAsync(dokument, ct).ConfigureAwait(false) is { } podstawa)
            {
                return podstawa;
            }
        }

        return null;
    }

    private async Task<Result<KursZaplaty>> KursAsync(Platnosc p, CancellationToken ct)
    {
        var nbp = await kursy.OstatniPrzedDniemAsync(p.Waluta, p.Data, null, ct).ConfigureAwait(false);
        if (p.Kurs is { } faktyczny)
        {
            // Kurs NBP służy tu tylko do porównania, więc jego brak niczego nie wstrzymuje.
            return new KursZaplaty(faktyczny, true, null, null, nbp.IsSuccess ? nbp.Value.Kurs : null);
        }

        return nbp.IsFailure ? nbp.Error : new KursZaplaty(nbp.Value.Kurs, false, nbp.Value.NumerTabeli, nbp.Value.DataObowiazywania, nbp.Value.Kurs);
    }
}

internal sealed class RoznicaKursowaPlatnosciHandler(ITenantContext tenant, RozliczanieRoznicKursowych rozliczanie) : IEventHandler<PrzypisaniePlatnosciZmienione>
{
    public async Task Handle(PrzypisaniePlatnosciZmienione domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        var wynik = await rozliczanie.UzgodnijAsync(new PlatnoscId(domainEvent.PlatnoscId), new RozrachunekId(domainEvent.RozrachunekId), cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            // Najczęściej chwilowy brak kursu — zdarzenie zostanie dostarczone ponownie, a gdyby się nie udało, zostaje „Przelicz” na liście różnic.
            throw new InvalidOperationException($"Nie można ustalić różnicy kursowej: {wynik.Error.Code}.");
        }
    }
}

/// <summary>Różnice kursowe jako źródło księgowania — do ponawiania odrzuconych.</summary>
internal sealed class RozniceDoKsiegowania(IRozniceKursoweRepository roznice) : IZrodloDokumentowKsiegowania
{
    public async Task<DokumentDoKsiegowania?> ZnajdzAsync(Guid id, CancellationToken cancellationToken) =>
        await roznice.GetAsync(new RoznicaKursowaId(id), cancellationToken).ConfigureAwait(false) is { Cofnieta: false } r ? RoznicaKursowaPostingRule.Dokument(r) : null;
}

public sealed record RoznicaKursowaDto(
    Guid Id, Guid PlatnoscId, Guid RozrachunekId, Guid DokumentId, string Numer, DateOnly Data, string Rodzaj, string Waluta, decimal KwotaWaluty, decimal KursDokumentu, decimal KursZaplaty,
    bool KursFaktyczny, string? TabelaNbp, DateOnly? DataTabeli, bool KursDoWyjasnienia, decimal Kwota, bool Cofnieta, Guid? CofaId)
{
    internal static RoznicaKursowaDto Z(RoznicaKursowa r) => new(
        r.Id.Value, r.PlatnoscId.Value, r.RozrachunekId.Value, r.DokumentId, r.Numer, r.Data, r.Rodzaj.ToString(), r.Waluta, r.KwotaWaluty, r.KursDokumentu, r.KursZaplaty, r.KursFaktyczny,
        r.TabelaNbp, r.DataTabeli, r.KursDoWyjasnienia, r.Kwota, r.Cofnieta, r.CofaId);
}

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record SzukajRoznicKursowych(DateOnly? Od, DateOnly? Do, Guid? PlatnoscId, Guid? RozrachunekId, string? Rodzaj, string? Sort, int? Limit, string? Kursor)
    : IQuery<CursorPage<RoznicaKursowaDto>>, ITenantScoped;

public sealed class SzukajRoznicKursowychValidator : AbstractValidator<SzukajRoznicKursowych>
{
    public SzukajRoznicKursowychValidator() =>
        RuleFor(x => x.Rodzaj).Must(s => Enum.TryParse<RodzajRoznicyKursowej>(s, true, out _)).When(x => !string.IsNullOrEmpty(x.Rodzaj)).WithMessage("Rodzaj: Dodatnia lub Ujemna.");
}

internal sealed class SzukajRoznicKursowychHandler(IRozniceKursoweRepository roznice, ICursorCodec cursors) : IRequestHandler<SzukajRoznicKursowych, Result<CursorPage<RoznicaKursowaDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["data"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<RoznicaKursowaDto>>> Handle(SzukajRoznicKursowych request, CancellationToken cancellationToken)
    {
        var strona = RozrachunkiSupport.Strona(cursors, request.Sort, Dozwolone, new SortField("data", true), request.Limit, request.Kursor);
        if (strona.IsFailure)
        {
            return strona.Error;
        }

        var (pole, przesuniecie, s) = strona.Value;
        var wiersze = await roznice.SzukajAsync(
            new KryteriaRoznicKursowych(
                request.Od, request.Do, request.PlatnoscId, request.RozrachunekId, Enum.TryParse<RodzajRoznicyKursowej>(request.Rodzaj, true, out var r) ? r : null, pole.Descending, przesuniecie,
                s.Limit),
            cancellationToken).ConfigureAwait(false);
        return RozrachunkiSupport.StronaWynikow(wiersze, cursors, strona.Value, RoznicaKursowaDto.Z);
    }
}

public sealed record PrzeliczenieRoznicDto(int Zmian, bool Obcieto);

/// <summary>Dolicza brakujące różnice dla płatności z zakresu dat (sprzed włączenia funkcji albo gdy zabrakło kursu).</summary>
[RequiresPermission("platnosci.edycja")]
[AllowApiKey]
public sealed record PrzeliczRozniceKursowe(DateOnly Od, DateOnly Do) : ICommand<PrzeliczenieRoznicDto>, ITenantScoped;

public sealed class PrzeliczRozniceKursoweValidator : AbstractValidator<PrzeliczRozniceKursowe>
{
    public PrzeliczRozniceKursoweValidator() => RuleFor(x => x.Do).GreaterThanOrEqualTo(x => x.Od).WithMessage("Data końcowa nie może być wcześniejsza niż początkowa.");
}

internal sealed class PrzeliczRozniceKursoweHandler(IRozniceKursoweRepository roznice, RozliczanieRoznicKursowych rozliczanie)
    : IRequestHandler<PrzeliczRozniceKursowe, Result<PrzeliczenieRoznicDto>>
{
    private const int Limit = 500;

    public async Task<Result<PrzeliczenieRoznicDto>> Handle(PrzeliczRozniceKursowe request, CancellationToken cancellationToken)
    {
        var platnosci = await roznice.PlatnosciWalutoweAsync(request.Od, request.Do, Limit, cancellationToken).ConfigureAwait(false);
        var zmian = 0;
        foreach (var p in platnosci)
        {
            foreach (var a in p.Alokacje.ToList())
            {
                var wynik = await rozliczanie.UzgodnijAsync(p.Id, a.RozrachunekId, cancellationToken).ConfigureAwait(false);
                if (wynik.IsFailure)
                {
                    return wynik.Error;
                }

                zmian += wynik.Value;
            }
        }

        return new PrzeliczenieRoznicDto(zmian, platnosci.Count == Limit);
    }
}
