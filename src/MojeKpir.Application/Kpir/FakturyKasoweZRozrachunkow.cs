using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir;

/// <summary>Wystawiona faktura roku z rozrachunkiem i nieanulowanymi płatnościami, które go rozliczają.</summary>
public sealed record FakturaZPlatnosciami(Faktura Faktura, Rozrachunek? Rozrachunek, IReadOnlyList<Platnosc> Platnosci);

public interface IFakturyZPlatnosciamiQueries
{
    /// <summary>Faktury sprzedaży wystawione w roku, bez proform i korekt (korekta zmienia kwotę rozrachunku faktury pierwotnej).</summary>
    Task<IReadOnlyList<FakturaZPlatnosciami>> RokuAsync(int rok, CancellationToken cancellationToken);
}

public enum StanPropozycjiKasowej
{
    Nowa,
    DoUzupelnienia,
    Aktualna,
    Pominieta,
}

/// <summary><see cref="Uwaga"/> mówi, dlaczego faktury nie da się przepisać.</summary>
public sealed record PropozycjaFakturyKasowejDto(
    Guid FakturaId, string Numer, DateOnly DataWystawienia, string? Kontrahent, decimal KwotaNaleznosci, decimal Uregulowano, DateOnly? OstatniaZaplata, string Stan, string? Uwaga);

internal sealed record PropozycjaKasowa(
    FakturaZPlatnosciami Zrodlo, FakturaKasowaKpir? Wpis, StanPropozycjiKasowej Stan, string? Powod, decimal Kwota, IReadOnlyList<UregulowanieFakturyKasowej> Uregulowania)
{
    public DaneFakturyKasowej Dane => new(
        Zrodlo.Faktura.DataWystawienia, Zrodlo.Faktura.Numer, Wpis?.Kontrahent ?? Skroc(Zrodlo.Faktura.Nabywca?.Nazwa), Kwota, Uregulowania, Wpis?.Uwagi);

    public static string? Skroc(string? nazwa) => nazwa?.Length > FakturaKasowaKpir.MaksymalnaDlugoscKontrahenta ? nazwa[..FakturaKasowaKpir.MaksymalnaDlugoscKontrahenta] : nazwa;

    /// <summary>
    /// Metoda kasowa obejmuje tylko faktury dla przedsiębiorców (art. 14c ust. 4), dlatego faktura bez NIP nabywcy nie jest przepisywana. Podmiotów powiązanych,
    /// rajów podatkowych i sprzedaży środków trwałych (ust. 5–6) program nie rozpoznaje, więc wybiera użytkownik. Wpłat wpisanych ręcznie nie zastępuje.
    /// </summary>
    public static PropozycjaKasowa Z(FakturaZPlatnosciami f, FakturaKasowaKpir? wpis)
    {
        var kwota = f.Rozrachunek?.Kwota ?? f.Faktura.BruttoRazem;
        var wplaty = new List<UregulowanieFakturyKasowej>();
        var zwrot = false;
        foreach (var p in f.Platnosci)
        {
            zwrot |= p.Kierunek != KierunekPlatnosci.Wplyw;
            wplaty.AddRange(p.Alokacje.Where(a => a.RozrachunekId == f.Rozrachunek!.Id).Select(a => new UregulowanieFakturyKasowej(p.Data, a.Kwota)));
        }

        List<UregulowanieFakturyKasowej> dni = [.. wplaty.GroupBy(w => w.Data).OrderBy(g => g.Key).Select(g => new UregulowanieFakturyKasowej(g.Key, g.Sum(w => w.Kwota)))];
        var powod = f.Faktura switch
        {
            { Waluta: not "PLN" } => "waluta",
            { Nabywca.Nip: null or "" } => "brak_nip",
            _ when kwota <= 0m => "kwota",
            _ when zwrot || dni.Sum(d => d.Kwota) > kwota => "zwrot",
            _ when wpis is not null && wpis.Uregulowania.GroupBy(u => u.Data).Any(g => g.Sum(u => u.Kwota) > (dni.Find(d => d.Data == g.Key)?.Kwota ?? 0m)) => "reczne",
            _ => null,
        };
        var stan = powod is not null ? StanPropozycjiKasowej.Pominieta
            : wpis is null ? StanPropozycjiKasowej.Nowa
            : wpis.KwotaNaleznosci == kwota && wpis.DataWystawienia == f.Faktura.DataWystawienia && wpis.Uregulowano == dni.Sum(d => d.Kwota) ? StanPropozycjiKasowej.Aktualna
            : StanPropozycjiKasowej.DoUzupelnienia;
        return new(f, wpis, stan, powod, kwota, dni);
    }
}

/// <summary>Faktury roku, które można przepisać do ewidencji faktur kasowych razem z datami zapłaty z rozrachunków.</summary>
[RequiresPermission("kpir.odczyt")]
public sealed record PropozycjeFakturKasowych(int Rok) : IQuery<IReadOnlyList<PropozycjaFakturyKasowejDto>>, ITenantScoped;

public sealed class PropozycjeFakturKasowychValidator : AbstractValidator<PropozycjeFakturKasowych>
{
    public PropozycjeFakturKasowychValidator() => RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").OverridePropertyName("rok").WithMessage("Rok 2000–2200.");
}

internal sealed class PropozycjeFakturKasowychHandler(IFakturyZPlatnosciamiQueries zrodlo, IFakturaKasowaRepository faktury, ITranslator translator)
    : IRequestHandler<PropozycjeFakturKasowych, Result<IReadOnlyList<PropozycjaFakturyKasowejDto>>>
{
    public async Task<Result<IReadOnlyList<PropozycjaFakturyKasowejDto>>> Handle(PropozycjeFakturKasowych request, CancellationToken cancellationToken)
    {
        var wpisy = (await faktury.ListAsync(request.Rok, cancellationToken).ConfigureAwait(false)).ToDictionary(f => f.Numer, StringComparer.Ordinal);
        var propozycje = (await zrodlo.RokuAsync(request.Rok, cancellationToken).ConfigureAwait(false)).Select(f => PropozycjaKasowa.Z(f, wpisy.GetValueOrDefault(f.Faktura.Numer!)));
        return Result<IReadOnlyList<PropozycjaFakturyKasowejDto>>.Success(
        [
            .. propozycje.Select(p => new PropozycjaFakturyKasowejDto(
                p.Zrodlo.Faktura.Id.Value, p.Zrodlo.Faktura.Numer!, p.Zrodlo.Faktura.DataWystawienia, p.Zrodlo.Faktura.Nabywca?.Nazwa, p.Kwota, p.Uregulowania.Sum(u => u.Kwota),
                p.Uregulowania.Count == 0 ? null : p.Uregulowania[^1].Data, p.Stan.ToString(), p.Powod is null ? null : translator.T($"kpir.faktura_kasowa.pominieta.{p.Powod}"))),
        ]);
    }
}

public sealed record PrzepisanoFakturyKasoweDto(int Dodano, int Uzupelniono);

/// <summary>Przepisuje wybrane faktury z datami zapłaty do ewidencji faktur kasowych (art. 24a ust. 1da). Rok musi mieć zadeklarowaną metodę kasową.</summary>
[RequiresPermission("kpir.ewidencje")]
public sealed record PrzepiszFakturyKasowe(int Rok, IReadOnlyList<Guid> Faktury) : ICommand<PrzepisanoFakturyKasoweDto>, ITenantScoped;

public sealed class PrzepiszFakturyKasoweValidator : AbstractValidator<PrzepiszFakturyKasowe>
{
    public const int MaksFaktur = 2000;

    public PrzepiszFakturyKasoweValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").OverridePropertyName("rok").WithMessage("Rok 2000–2200.");
        RuleFor(x => x.Faktury).Must(f => f is { Count: > 0 and <= MaksFaktur }).OverridePropertyName("faktury").WithMessage($"Wybierz od 1 do {MaksFaktur} faktur.");
    }
}

internal sealed class PrzepiszFakturyKasoweHandler(
    IFakturyZPlatnosciamiQueries zrodlo, IFakturaKasowaRepository faktury, IMetodaKasowaRepository metody, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<PrzepiszFakturyKasowe, Result<PrzepisanoFakturyKasoweDto>>
{
    public async Task<Result<PrzepisanoFakturyKasoweDto>> Handle(PrzepiszFakturyKasowe request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        if (await metody.GetAsync(request.Rok, cancellationToken).ConfigureAwait(false) is null)
        {
            return Error.BusinessRule("kpir.metoda_kasowa_niestosowana", "Najpierw zapisz, że w tym roku stosujesz metodę kasową.");
        }

        var wybrane = request.Faktury.ToHashSet();
        var zrodla = (await zrodlo.RokuAsync(request.Rok, cancellationToken).ConfigureAwait(false)).Where(f => wybrane.Contains(f.Faktura.Id.Value)).ToList();
        if (zrodla.Count != wybrane.Count)
        {
            return FakturyKasoweSupport.NieIstnieje;
        }

        var wpisy = (await faktury.ListAsync(request.Rok, cancellationToken).ConfigureAwait(false)).ToDictionary(f => f.Numer, StringComparer.Ordinal);
        var (dodano, uzupelniono) = (0, 0);
        foreach (var z in zrodla)
        {
            var p = PropozycjaKasowa.Z(z, wpisy.GetValueOrDefault(z.Faktura.Numer!));
            if (p.Stan == StanPropozycjiKasowej.Pominieta)
            {
                return Error.BusinessRule("kpir.faktura_kasowa_pominieta", $"Faktury {z.Faktura.Numer} nie można przepisać z rozrachunków.").WithArgs(("numer", z.Faktura.Numer!));
            }

            if (p.Stan == StanPropozycjiKasowej.Nowa)
            {
                var nowa = FakturaKasowaKpir.Utworz(new FakturaKasowaId(ids.NewId()), tenantId, p.Dane, time.GetUtcNow());
                if (nowa.IsFailure)
                {
                    return nowa.Error;
                }

                faktury.Add(nowa.Value);
                dodano++;
            }
            else if (p.Stan == StanPropozycjiKasowej.DoUzupelnienia)
            {
                // Lista jest bez śledzenia zmian — do zapisu potrzebny jest śledzony wpis.
                var wynik = (await faktury.GetAsync(p.Wpis!.Id, cancellationToken).ConfigureAwait(false))!.Zmien(p.Dane);
                if (wynik.IsFailure)
                {
                    return wynik.Error;
                }

                uzupelniono++;
            }
        }

        return new PrzepisanoFakturyKasoweDto(dodano, uzupelniono);
    }
}
