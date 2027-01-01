using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Security;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Idempotency;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Pojazdy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.Pojazdy;

public interface IPojazdRepository
{
    void Add(Pojazd pojazd);

    void Remove(Pojazd pojazd);

    Task<Pojazd?> GetAsync(PojazdId id, CancellationToken cancellationToken);

    /// <summary>Pojazdy (bez śledzenia) wg nazwy; <paramref name="uzywane"/> = <c>null</c> — także wycofane.</summary>
    Task<IReadOnlyList<Pojazd>> ListAsync(bool? uzywane, CancellationToken cancellationToken);

    void Add(Przejazd przejazd);

    void Remove(Przejazd przejazd);

    Task<Przejazd?> PrzejazdAsync(PojazdId pojazd, PrzejazdId id, CancellationToken cancellationToken);

    /// <summary>Wpisy przebiegu (bez śledzenia) w kolejności numerów.</summary>
    Task<IReadOnlyList<Przejazd>> PrzejazdyAsync(PojazdId pojazd, DateOnly? od, DateOnly? @do, CancellationToken cancellationToken);

    void Add(KorektaVatPojazdu korekta);

    /// <summary>Korekty VAT ujęte w ewidencji (bez śledzenia), wg miesiąca.</summary>
    Task<IReadOnlyList<KorektaVatPojazdu>> KorektyVatAsync(PojazdId pojazd, CancellationToken cancellationToken);

    /// <summary>Dokumenty zakupu (bez śledzenia) z pozycjami przypisanymi do pojazdu, wg daty wystawienia; <c>null</c> — bez ograniczenia dat.</summary>
    Task<IReadOnlyList<DokumentZakupu>> WydatkiAsync(PojazdId pojazd, DateOnly? od, DateOnly? @do, CancellationToken cancellationToken);
}

// ---------- DTO ----------

public sealed record PojazdDane(
    string? NumerRejestracyjny, string? Marka, string? Model, string? Rodzaj, string? Tytul, string? Naped, int? EmisjaCo2, DateOnly DataOd, decimal? Wartosc = null,
    decimal? WartoscUbezpieczenia = null, Guid? SrodekTrwalyId = null, string? Uwagi = null, IReadOnlyDictionary<string, FieldNode>? PolaWlasne = null, DateOnly? DataNabycia = null,
    decimal? VatNabycia = null)
{
    internal DanePojazdu DoDomeny() => new(NumerRejestracyjny, Marka, Model, Rodzaj, Tytul, Naped, EmisjaCo2, DataOd, Wartosc, WartoscUbezpieczenia, SrodekTrwalyId, Uwagi, DataNabycia, VatNabycia);
}

public sealed record OkresUzytkowaniaDto(
    DateOnly Od, SposobUzytkowania Sposob, string SposobEtykieta, string? Podstawa, string? PodstawaEtykieta, bool Ewidencja, int? LicznikOd, DateOnly? TerminVat26, DateOnly? Vat26);

public sealed record ZamkniecieEwidencjiDto(DateOnly Od, DateOnly Do, int LicznikOd, int LicznikDo, int Km, int LiczbaWpisow);

/// <summary>Miesiąc ewidencji czekający na zamknięcie; <paramref name="LicznikWgWpisow"/> — stan początkowy powiększony o wpisane kilometry.</summary>
public sealed record MiesiacDoZamknieciaDto(DateOnly Od, DateOnly Do, int LicznikOd, int LicznikWgWpisow);

/// <summary>Jak dziś rozlicza się dany rodzaj wydatku; <paramref name="Uwaga"/> — czego brakuje w karcie, żeby go rozliczyć.</summary>
public sealed record ZasadaWydatkuDto(string Kod, string Etykieta, string Podstawa, decimal? ProcentVat, decimal? ProcentKup, decimal? Limit, decimal? Wartosc, string? Uwaga);

public sealed record PojazdDto(
    Guid Id, string Nazwa, string NumerRejestracyjny, string Marka, string Model, string Rodzaj, string RodzajEtykieta, string Tytul, string TytulEtykieta, string Naped, string NapedEtykieta,
    int? EmisjaCo2, DateOnly DataOd, DateOnly? DataDo, decimal? Wartosc, decimal? WartoscUbezpieczenia, Guid? SrodekTrwalyId, string? Uwagi, SposobUzytkowania Sposob, string SposobEtykieta,
    bool Ewidencja, bool MoznaOtworzyc, bool Vat26Dotyczy, MiesiacDoZamknieciaDto? DoZamkniecia, IReadOnlyList<OkresUzytkowaniaDto> Okresy, IReadOnlyList<ZamkniecieEwidencjiDto> Zamkniecia,
    IReadOnlyList<ZasadaWydatkuDto> Wydatki, IReadOnlyList<string> Ostrzezenia)
{
    public DateOnly? DataNabycia { get; init; }

    public decimal? VatNabycia { get; init; }

    /// <summary>Czy na karcie jest umowa leasingu; harmonogram podaje <c>GET /pojazdy/{id}/leasing</c>.</summary>
    public bool Leasing { get; init; }

    public bool LeasingDotyczy { get; init; }

    public IReadOnlyDictionary<string, FieldNode>? PolaWlasne { get; init; }
}

public sealed record PojazdPodsumowanieDto(
    Guid Id, string NumerRejestracyjny, string Marka, string Model, string Rodzaj, string Tytul, string Sposob, decimal? ProcentVat, decimal? ProcentKup, DateOnly DataOd, DateOnly? DataDo)
{
    public IReadOnlyDictionary<string, FieldNode>? PolaWlasne { get; init; }
}

public static class PojazdySupport
{
    public const string TypZasobu = "pojazd";

    public static readonly Error NieIstnieje = Error.NotFound("pojazd.nie_istnieje", "Pojazd nie istnieje.");
    public static readonly Error NumerZajety = Error.Conflict("pojazd.numer_zajety", "Używany pojazd o tym numerze rejestracyjnym już istnieje.");

    public static string KluczSposobu(SposobUzytkowania s) => s == SposobUzytkowania.Wylaczny ? "pojazd.sposob.wylaczny" : "pojazd.sposob.mieszany";
}

/// <summary>Karta pojazdu z rozliczeniem każdego rodzaju wydatku na dziś.</summary>
public sealed class PojazdOdczyt(IPojazdRepository pojazdy, RegulyPojazdowDostep reguly, IBusinessCalendar kalendarz, ITranslator translator, ICustomFieldsService poleWlasne)
{
    internal async Task<Result<PojazdDto>> ZAsync(Pojazd p, CancellationToken ct)
    {
        var dzis = kalendarz.Today();
        var r = await reguly.NaDzienAsync(dzis, ct).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var ostrzezenia = new List<string>();
        var zasady = new List<ZasadaWydatkuDto>();
        foreach (var w in r.Value.Wydatki.Where(w => w.Dla(p.Tytul)))
        {
            var wynik = RozliczaniePojazdu.Rozlicz(p, w.Kod, p.DataDo ?? dzis, dzis, r.Value);
            ostrzezenia.AddRange(wynik.IsSuccess ? wynik.Value.Ostrzezenia : []);
            zasady.Add(wynik.IsSuccess
                ? new ZasadaWydatkuDto(w.Kod, translator.T($"pojazd.wydatek.{w.Kod}"), w.Jednostka, wynik.Value.ProcentVat, wynik.Value.ProcentKup, wynik.Value.Limit, wynik.Value.Wartosc, null)
                : new ZasadaWydatkuDto(w.Kod, translator.T($"pojazd.wydatek.{w.Kod}"), w.Jednostka, null, null, null, null, translator.Translate(wynik.Error)));
        }

        PodstawaWylacznosci? Podstawa(OkresUzytkowania o) => r.Value.Podstawy.FirstOrDefault(x => x.Kod == o.Podstawa);
        MiesiacDoZamknieciaDto? doZamkniecia = null;
        if (p.DoZamkniecia() is { } z)
        {
            var km = (await pojazdy.PrzejazdyAsync(p.Id, z.Od, z.Do, ct).ConfigureAwait(false)).Sum(x => x.Km);
            doZamkniecia = new MiesiacDoZamknieciaDto(z.Od, z.Do, z.Licznik, z.Licznik + km);
        }

        var sposob = p.NaDzien(dzis)?.Sposob ?? SposobUzytkowania.Mieszany;
        return new PojazdDto(
            p.Id.Value, p.Nazwa, p.NumerRejestracyjny, p.Marka, p.Model, p.Rodzaj, translator.T($"pojazd.rodzaj.{p.Rodzaj}"), p.Tytul, translator.T($"pojazd.tytul.{p.Tytul}"), p.Naped,
            translator.T($"pojazd.naped.{p.Naped}"), p.EmisjaCo2, p.DataOd, p.DataDo, p.Wartosc, p.WartoscUbezpieczenia, p.SrodekTrwalyId, p.Uwagi, sposob, translator.T(PojazdySupport.KluczSposobu(sposob)),
            p.BiezacaEwidencja is not null, p.BiezacaEwidencja is { } biezaca && p.EwidencjaZamknietaDo >= biezaca.Od, p.Uzywany && p.Okresy is [.., var ostatni] && Podstawa(ostatni) is { WymagaVat26: true }, doZamkniecia,
            [
                .. p.Okresy.Select(o => new OkresUzytkowaniaDto(
                    o.Od, o.Sposob, translator.T(PojazdySupport.KluczSposobu(o.Sposob)), o.Podstawa, o.Podstawa is null ? null : translator.T($"pojazd.podstawa.{o.Podstawa}"), o.Ewidencja, o.LicznikOd,
                    Podstawa(o) is { WymagaVat26: true } ? RozliczaniePojazdu.TerminVat26(o, r.Value) : null, o.Vat26)),
            ],
            [.. p.Zamkniecia.Select(x => new ZamkniecieEwidencjiDto(x.Od, x.Do, x.LicznikOd, x.LicznikDo, x.Km, x.LiczbaWpisow))], zasady,
            [.. ostrzezenia.Distinct(StringComparer.Ordinal).Select(k => translator.T(k))])
        {
            DataNabycia = p.DataNabycia,
            VatNabycia = p.VatNabycia,
            Leasing = p.Leasing is not null,
            LeasingDotyczy = p.Leasing is not null || Pojazd.MoznaDodacLeasing(p.Tytul, r.Value.Wydatki),
            PolaWlasne = await poleWlasne.ReadAsync(PojazdySupport.TypZasobu, p, p.Id.Value, true, ct).ConfigureAwait(false),
        };
    }
}

public sealed class PojazdDaneValidator : AbstractValidator<PojazdDane>
{
    public PojazdDaneValidator()
    {
        RuleFor(x => x.DataOd).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data: rok 2000–2200.");
        RuleFor(x => x.NumerRejestracyjny).MaximumLength(40);
        RuleFor(x => x.Rodzaj).MaximumLength(Pojazd.MaksymalnaDlugoscKodu);
        RuleFor(x => x.Tytul).MaximumLength(Pojazd.MaksymalnaDlugoscKodu);
        RuleFor(x => x.Naped).MaximumLength(Pojazd.MaksymalnaDlugoscKodu);
    }
}

// ---------- Zapytania ----------

[RequiresPermission("pojazdy.odczyt")]
[AllowApiKey]
public sealed record ListaPojazdow(bool? Uzywane) : IQuery<IReadOnlyList<PojazdPodsumowanieDto>>, ITenantScoped;

internal sealed class ListaPojazdowHandler(IPojazdRepository pojazdy, RegulyPojazdowDostep reguly, IBusinessCalendar kalendarz, ICustomFieldsService poleWlasne)
    : IRequestHandler<ListaPojazdow, Result<IReadOnlyList<PojazdPodsumowanieDto>>>
{
    public async Task<Result<IReadOnlyList<PojazdPodsumowanieDto>>> Handle(ListaPojazdow request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var r = await reguly.NaDzienAsync(dzis, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var wynik = new List<PojazdPodsumowanieDto>();
        foreach (var p in await pojazdy.ListAsync(request.Uzywane, cancellationToken).ConfigureAwait(false))
        {
            var biezace = r.Value.Wydatki.FirstOrDefault(w => w.WgUzytkowania) is { } w && RozliczaniePojazdu.Rozlicz(p, w.Kod, p.DataDo ?? dzis, dzis, r.Value) is { IsSuccess: true } x ? x.Value : null;
            wynik.Add(new PojazdPodsumowanieDto(
                p.Id.Value, p.NumerRejestracyjny, p.Marka, p.Model, p.Rodzaj, p.Tytul, (p.NaDzien(dzis)?.Sposob ?? SposobUzytkowania.Mieszany).ToString(), biezace?.ProcentVat, biezace?.ProcentKup, p.DataOd, p.DataDo)
            {
                PolaWlasne = await poleWlasne.ReadAsync(PojazdySupport.TypZasobu, p, p.Id.Value, false, cancellationToken).ConfigureAwait(false),
            });
        }

        return wynik;
    }
}

[RequiresPermission("pojazdy.odczyt")]
[AllowApiKey]
public sealed record PobierzPojazd(Guid Id) : IQuery<PojazdDto>, ITenantScoped;

internal sealed class PobierzPojazdHandler(IPojazdRepository pojazdy, PojazdOdczyt odczyt) : IRequestHandler<PobierzPojazd, Result<PojazdDto>>
{
    public async Task<Result<PojazdDto>> Handle(PobierzPojazd request, CancellationToken cancellationToken) =>
        await pojazdy.GetAsync(new PojazdId(request.Id), cancellationToken).ConfigureAwait(false) is { } p
            ? await odczyt.ZAsync(p, cancellationToken).ConfigureAwait(false)
            : PojazdySupport.NieIstnieje;
}

/// <summary>Wydatek na pojazd: <paramref name="Kwota"/> — w złotych po odjęciu odliczonego podatku, <paramref name="Koszt"/> — część będąca kosztem podatkowym.</summary>
public sealed record WydatekPojazduDto(
    Guid DokumentId, string Numer, DateOnly Data, string Rodzaj, string Opis, decimal VatOdliczony, decimal Kwota, decimal Koszt, decimal PozaKosztem);

public sealed record OdpisPojazduDto(int Rok, int Miesiac, decimal Kwota, decimal Koszt, decimal PozaKosztem);

public sealed record RozliczeniePojazduDto(
    int Rok, IReadOnlyList<WydatekPojazduDto> Wydatki, IReadOnlyList<OdpisPojazduDto> Odpisy, decimal VatOdliczony, decimal Kwota, decimal Koszt, decimal PozaKosztem);

/// <summary>Zatwierdzone wydatki i odpisy roku: ile jest kosztem, a ile ograniczył przepis.</summary>
[RequiresPermission("pojazdy.odczyt")]
[AllowApiKey]
public sealed record RozliczeniePojazdu(Guid Id, int Rok) : IQuery<RozliczeniePojazduDto>, ITenantScoped;

public sealed class RozliczeniePojazduValidator : AbstractValidator<RozliczeniePojazdu>
{
    public RozliczeniePojazduValidator() => RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
}

internal sealed class RozliczeniePojazduHandler(IPojazdRepository pojazdy, ISrodekTrwalyRepository srodki, ITranslator translator) : IRequestHandler<RozliczeniePojazdu, Result<RozliczeniePojazduDto>>
{
    public async Task<Result<RozliczeniePojazduDto>> Handle(RozliczeniePojazdu request, CancellationToken cancellationToken)
    {
        if (await pojazdy.GetAsync(new PojazdId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return PojazdySupport.NieIstnieje;
        }

        var dokumenty = await pojazdy.WydatkiAsync(p.Id, new DateOnly(request.Rok, 1, 1), new DateOnly(request.Rok, 12, 31), cancellationToken).ConfigureAwait(false);
        List<WydatekPojazduDto> wydatki =
        [
            .. from d in dokumenty
               where d.Status == StatusDokumentuZakupu.Zatwierdzony
               from x in d.Pozycje
               where x.Przypisanie?.ObiektId == p.Id.Value
               let kwota = d.WydatekNetto(x) ?? 0m
               let koszt = x.KwotaKosztu ?? 0m
               select new WydatekPojazduDto(d.Id.Value, d.NumerObcy, d.DataWystawienia, translator.T($"pojazd.wydatek.{x.Przypisanie!.Wydatek.Split('.')[^1]}"), x.Opis, x.VatOdliczony ?? 0m, kwota, koszt, kwota - koszt),
        ];
        var srodek = p.SrodekTrwalyId is { } id ? await srodki.GetAsync(new SrodekTrwalyId(id), cancellationToken).ConfigureAwait(false) : null;
        List<OdpisPojazduDto> odpisy =
            [.. (srodek?.Odpisy ?? []).Where(o => o.Rok == request.Rok).Select(o => new OdpisPojazduDto(o.Rok, o.Miesiac, o.Kwota, o.KosztPodatkowy, o.Kwota - o.KosztPodatkowy))];
        return new RozliczeniePojazduDto(
            request.Rok, wydatki, odpisy, wydatki.Sum(w => w.VatOdliczony), wydatki.Sum(w => w.Kwota) + odpisy.Sum(o => o.Kwota), wydatki.Sum(w => w.Koszt) + odpisy.Sum(o => o.Koszt),
            wydatki.Sum(w => w.PozaKosztem) + odpisy.Sum(o => o.PozaKosztem));
    }
}

// ---------- Komendy ----------

[RequiresPermission("pojazdy.edycja")]
[AllowApiKey]
public sealed record DodajPojazd(PojazdDane Dane) : ICommand<PojazdDto>, ITenantScoped, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class DodajPojazdValidator : AbstractValidator<DodajPojazd>
{
    public DodajPojazdValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new PojazdDaneValidator());
}

[RequiresPermission("pojazdy.edycja")]
[AllowApiKey]
public sealed record ZmienPojazd(Guid Id, PojazdDane Dane) : ICommand<PojazdDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienPojazdValidator : AbstractValidator<ZmienPojazd>
{
    public ZmienPojazdValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new PojazdDaneValidator());
}

internal sealed class ZapisPojazduHandler(
    IPojazdRepository pojazdy, RegulyPojazdowDostep reguly, ISrodekTrwalyRepository srodki, PojazdOdczyt odczyt, ICustomFieldsService poleWlasne, ITenantContext tenant, IIdGenerator ids,
    ICurrentPermissions permissions, IBusinessCalendar kalendarz, TimeProvider time) : IRequestHandler<DodajPojazd, Result<PojazdDto>>, IRequestHandler<ZmienPojazd, Result<PojazdDto>>
{
    public async Task<Result<PojazdDto>> Handle(DodajPojazd request, CancellationToken cancellationToken)
    {
        var r = await reguly.NaDzienAsync(kalendarz.Today(), cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var dane = await DaneAsync(request.Dane, null, cancellationToken).ConfigureAwait(false);
        var p = Pojazd.Utworz(new PojazdId(ids.NewId()), tenant.Current!.Value, dane, r.Value, time.GetUtcNow());
        if (p.IsFailure)
        {
            return p.Error;
        }

        pojazdy.Add(p.Value);
        return await ZakonczAsync(p.Value, request.Dane, true, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PojazdDto>> Handle(ZmienPojazd request, CancellationToken cancellationToken)
    {
        if (await pojazdy.GetAsync(new PojazdId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return PojazdySupport.NieIstnieje;
        }

        var r = await reguly.NaDzienAsync(kalendarz.Today(), cancellationToken).ConfigureAwait(false);
        var wynik = r.IsFailure ? r.Error : p.Zmien(await DaneAsync(request.Dane, p.SrodekTrwalyId, cancellationToken).ConfigureAwait(false), r.Value);
        return wynik.IsFailure ? wynik.Error : await ZakonczAsync(p, request.Dane, false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Bez dostępu do ewidencji środków trwałych powiązanie zostaje takie, jakie było.</summary>
    private async Task<DanePojazdu> DaneAsync(PojazdDane dane, Guid? obecny, CancellationToken ct) =>
        (await permissions.GetAsync(ct).ConfigureAwait(false))?.Codes.Contains("srodki-trwale.odczyt") == true ? dane.DoDomeny() : dane.DoDomeny() with { SrodekTrwalyId = obecny };

    private async Task<Result<PojazdDto>> ZakonczAsync(Pojazd p, PojazdDane dane, bool nowy, CancellationToken ct)
    {
        var inne = (await pojazdy.ListAsync(null, ct).ConfigureAwait(false)).Where(x => x.Id != p.Id).ToList();
        if (p.Uzywany && inne.Exists(x => x.Uzywany && x.NumerRejestracyjny == p.NumerRejestracyjny))
        {
            return PojazdySupport.NumerZajety;
        }

        if (p.SrodekTrwalyId is { } srodek)
        {
            var blad = inne.Exists(x => x.SrodekTrwalyId == srodek) ? "Ten środek trwały ma już kartę pojazdu."
                : await srodki.GetAsync(new SrodekTrwalyId(srodek), ct).ConfigureAwait(false) is null ? "Środek trwały nie istnieje." : null;
            if (blad is not null)
            {
                return Error.Validation("pojazd.niepoprawny", "Dane pojazdu są niepoprawne.", new Dictionary<string, string[]> { ["srodekTrwalyId"] = [blad] });
            }
        }

        var pola = await poleWlasne.ApplyAsync(PojazdySupport.TypZasobu, p, p.Id.Value, dane.PolaWlasne, nowy, ct).ConfigureAwait(false);
        return pola.IsFailure ? pola.Error : await odczyt.ZAsync(p, ct).ConfigureAwait(false);
    }
}

[RequiresPermission("pojazdy.edycja")]
public sealed record UsunPojazd(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunPojazdHandler(IPojazdRepository pojazdy) : IRequestHandler<UsunPojazd, Result>
{
    public async Task<Result> Handle(UsunPojazd request, CancellationToken cancellationToken)
    {
        if (await pojazdy.GetAsync(new PojazdId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return PojazdySupport.NieIstnieje;
        }

        var uzyty = (await pojazdy.PrzejazdyAsync(p.Id, null, null, cancellationToken).ConfigureAwait(false)).Count > 0
            || (await pojazdy.WydatkiAsync(p.Id, null, null, cancellationToken).ConfigureAwait(false)).Count > 0
            || (await pojazdy.KorektyVatAsync(p.Id, cancellationToken).ConfigureAwait(false)).Count > 0;
        var wynik = p.OznaczUsuniecie(uzyty);
        if (wynik.IsSuccess)
        {
            pojazdy.Remove(p);
        }

        return wynik;
    }
}

public sealed record ZmianaSposobuDane(DateOnly Od, SposobUzytkowania Sposob, string? Podstawa = null, int? Licznik = null, DateOnly? PierwszyWydatek = null);

/// <summary>Zmiana sposobu używania od wskazanego dnia; kończy albo rozpoczyna ewidencję przebiegu.</summary>
[RequiresPermission("pojazdy.edycja")]
[AllowApiKey]
public sealed record UstawSposobUzytkowania(Guid Id, ZmianaSposobuDane Dane) : ICommand<PojazdDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class UstawSposobUzytkowaniaValidator : AbstractValidator<UstawSposobUzytkowania>
{
    public UstawSposobUzytkowaniaValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Od).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data: rok 2000–2200.").When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Podstawa).MaximumLength(Pojazd.MaksymalnaDlugoscKodu).When(x => x.Dane is not null);
    }
}

/// <summary>Dzień złożenia informacji VAT-26 w urzędzie; <c>null</c> cofa pomyłkę.</summary>
[RequiresPermission("pojazdy.edycja")]
[AllowApiKey]
public sealed record ZapiszVat26(Guid Id, DateOnly? Data) : ICommand<PojazdDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

[RequiresPermission("pojazdy.edycja")]
[AllowApiKey]
public sealed record WycofajPojazd(Guid Id, DateOnly Data, int? Licznik) : ICommand<PojazdDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

[RequiresPermission("pojazdy.edycja")]
[AllowApiKey]
public sealed record PrzywrocPojazd(Guid Id) : ICommand<PojazdDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

/// <summary>Zamyka kolejny miesiąc ewidencji przebiegu stanem licznika z jego ostatniego dnia.</summary>
[RequiresPermission("pojazdy.przebieg")]
[AllowApiKey]
public sealed record ZamknijPrzebieg(Guid Id, int Rok, int Miesiac, int Licznik) : ICommand<PojazdDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZamknijPrzebiegValidator : AbstractValidator<ZamknijPrzebieg>
{
    public ZamknijPrzebiegValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
        RuleFor(x => x.Miesiac).InclusiveBetween(1, 12).WithErrorCode("kpir.okres").WithMessage("Miesiąc 1–12.");
        RuleFor(x => x.Licznik).InclusiveBetween(0, Pojazd.MaksymalnyLicznik);
    }
}

/// <summary>Otwiera ostatnio zamknięty miesiąc ewidencji, żeby poprawić wpisy — z powodem w dzienniku audytu.</summary>
[RequiresPermission("pojazdy.przebieg")]
public sealed record OtworzPrzebieg(Guid Id, string? Powod) : ICommand<PojazdDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZmianyPojazduHandler(IPojazdRepository pojazdy, RegulyPojazdowDostep reguly, PojazdOdczyt odczyt, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<UstawSposobUzytkowania, Result<PojazdDto>>, IRequestHandler<ZapiszVat26, Result<PojazdDto>>, IRequestHandler<WycofajPojazd, Result<PojazdDto>>,
        IRequestHandler<PrzywrocPojazd, Result<PojazdDto>>, IRequestHandler<ZamknijPrzebieg, Result<PojazdDto>>, IRequestHandler<OtworzPrzebieg, Result<PojazdDto>>
{
    public Task<Result<PojazdDto>> Handle(UstawSposobUzytkowania request, CancellationToken cancellationToken)
    {
        var d = request.Dane;
        return ZmienAsync(
            request.Id, async p => p.UstawSposob(
                new DaneSposobuUzytkowania(d.Od, d.Sposob, string.IsNullOrWhiteSpace(d.Podstawa) ? null : d.Podstawa, d.Licznik, d.PierwszyWydatek), (await RegulyAsync(cancellationToken).ConfigureAwait(false)).Value,
                await NiezamknieteAsync(p, cancellationToken).ConfigureAwait(false), time.GetUtcNow()),
            cancellationToken);
    }

    public Task<Result<PojazdDto>> Handle(ZapiszVat26 request, CancellationToken cancellationToken) =>
        ZmienAsync(request.Id, async p => p.ZapiszVat26(request.Data, (await RegulyAsync(cancellationToken).ConfigureAwait(false)).Value, kalendarz.Today()), cancellationToken);

    public Task<Result<PojazdDto>> Handle(WycofajPojazd request, CancellationToken cancellationToken) =>
        ZmienAsync(request.Id, async p => p.Wycofaj(request.Data, request.Licznik, await NiezamknieteAsync(p, cancellationToken).ConfigureAwait(false), time.GetUtcNow()), cancellationToken);

    public Task<Result<PojazdDto>> Handle(PrzywrocPojazd request, CancellationToken cancellationToken) =>
        ZmienAsync(
            request.Id,
            async p => (await pojazdy.ListAsync(true, cancellationToken).ConfigureAwait(false)).Any(x => x.Id != p.Id && x.NumerRejestracyjny == p.NumerRejestracyjny) ? PojazdySupport.NumerZajety : p.Przywroc(),
            cancellationToken);

    public Task<Result<PojazdDto>> Handle(ZamknijPrzebieg request, CancellationToken cancellationToken) =>
        ZmienAsync(
            request.Id,
            async p => p.ZamknijMiesiac(request.Rok, request.Miesiac, request.Licznik, await NiezamknieteAsync(p, cancellationToken).ConfigureAwait(false), time.GetUtcNow(), kalendarz.Today()),
            cancellationToken);

    public Task<Result<PojazdDto>> Handle(OtworzPrzebieg request, CancellationToken cancellationToken) =>
        ZmienAsync(request.Id, p => Task.FromResult(p.OtworzOstatni(request.Powod)), cancellationToken);

    private Task<Result<RegulyPojazdow>> RegulyAsync(CancellationToken ct) => reguly.NaDzienAsync(kalendarz.Today(), ct);

    private Task<IReadOnlyList<Przejazd>> NiezamknieteAsync(Pojazd p, CancellationToken ct) => pojazdy.PrzejazdyAsync(p.Id, p.EwidencjaZamknietaDo?.AddDays(1), null, ct);

    private async Task<Result<PojazdDto>> ZmienAsync(Guid id, Func<Pojazd, Task<Result>> zmiana, CancellationToken ct)
    {
        if (await pojazdy.GetAsync(new PojazdId(id), ct).ConfigureAwait(false) is not { } p)
        {
            return PojazdySupport.NieIstnieje;
        }

        if (await RegulyAsync(ct).ConfigureAwait(false) is { IsFailure: true } brak)
        {
            return brak.Error;
        }

        var wynik = await zmiana(p).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : await odczyt.ZAsync(p, ct).ConfigureAwait(false);
    }
}
