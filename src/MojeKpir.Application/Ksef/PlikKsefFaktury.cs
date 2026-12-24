using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Dokumenty.Wydruki;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

public sealed record ProblemKsefDto(string Kod, string Komunikat, bool Blokuje);

/// <summary>Niezgodność pliku z wymogami KSeF lub schematem; <paramref name="Element"/> — nazwa pola struktury FA.</summary>
public sealed record BladPlikuKsefDto(string Kod, string Komunikat, int? Linia, int? Pozycja, string? Element);

/// <summary>Kiedy w dniu wystawienia wolno było jeszcze wystawić fakturę poza KSeF; bez progów — nigdy ze względu na wartość sprzedaży.</summary>
public sealed record ObowiazekKsefDto(decimal? ProgSprzedazyRoku, int? RokProgu, decimal? ProgSprzedazyMiesiaca);

/// <summary><paramref name="Gotowa"/> — dane są kompletne, a plik wystawionej faktury zgodny z wymogami KSeF i schematem (szkic nie ma jeszcze numeru — sprawdzamy same dane).</summary>
public sealed record SprawdzenieKsefDto(
    string Struktura, bool Gotowa, IReadOnlyList<ProblemKsefDto> Problemy, IReadOnlyList<BladPlikuKsefDto> BledyPliku, ObowiazekKsefDto? Obowiazek);

public sealed record PlikKsefDto(byte[] Tresc, string NazwaPliku);

/// <summary>Buduje i sprawdza plik FA faktury sprzedaży wg struktury obowiązującej w dniu wystawienia.</summary>
internal sealed class PlikFakturyKsef(
    ZapisFa zapis, SprawdzaniePlikuFa sprawdzanie, IEnumerable<ISprawdzenieFa> sprawdzenia, IRuleSetResolver reguly, IFirmaRepository firmy, PdfFakturyService wydruk,
    IBusinessCalendar kalendarz, ITranslator translator, IKsefRepository ksef, NumeryKsefFaktur numery)
{
    /// <summary>Środowisko, do którego firma wysyła faktury; bez połączenia — produkcja.</summary>
    public async Task<SrodowiskoKsef> SrodowiskoAsync(CancellationToken ct) =>
        (await ksef.PolaczenieAsync(ct).ConfigureAwait(false))?.Srodowisko ?? SrodowiskoKsef.Produkcja;

    /// <summary>Plik z odwołaniami do numerów KSeF nadanych w środowisku <paramref name="srodowisko"/>.</summary>
    public async Task<Result<(SprawdzenieKsefDto Sprawdzenie, byte[]? Tresc, RegulaFa Regula)>> PrzygotujAsync(Faktura f, SrodowiskoKsef srodowisko, CancellationToken ct)
    {
        var zestaw = await reguly.ForAsync(f.DataWystawienia, ct).ConfigureAwait(false);
        var regula = zestaw.Get(KsefRuleKeys.Fa);
        if (regula.IsFailure)
        {
            return KsefSupport.BrakStruktury;
        }

        var zagraniczna = FakturySupport.Transakcje(zestaw).Any(z => f.Pozycje.Any(p => p.StawkaVat == z.Kod));
        var kasowa = !zagraniczna && (await firmy.GetAsync(ct).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.KasowyVat, f.DataWystawienia)?.Wartosc == "tak";
        var rachunek = await wydruk.RachunekAsync(f.Waluta, ct).ConfigureAwait(false);
        // Plik trafia do polskiego systemu — nazwa przyczyny korekty zawsze po polsku, niezależnie od języka użytkownika.
        var przyczyna = f.Korekta?.Przyczyna is { } p ? translator.ForLanguage("pl").T($"faktura.przyczyna_korekty.{p.Kod}") : null;
        var kontekst = new KontekstFa(f, regula.Value, kalendarz.Today(), kasowa, rachunek is null ? null : new RachunekFa(rachunek.Iban, rachunek.NazwaBanku), przyczyna)
        {
            NumeryKsef = (await numery.OdwolaniaAsync(f, srodowisko, ct).ConfigureAwait(false)).Where(w => w.NumerKsef is not null).ToDictionary(w => w.NumerFaktury, w => w.NumerKsef!),
        };
        var problemy = sprawdzenia.SelectMany(s => s.Sprawdz(kontekst)).ToList();
        byte[]? tresc = null;
        IReadOnlyList<BladPlikuFa> bledy = [];
        var kompletna = !problemy.Exists(x => x.Blokuje);

        // Szkic nie ma numeru, więc jego plik nie może być zgodny ze schematem — sprawdzamy same dane.
        if (kompletna && f.Status == StatusFaktury.Wystawiona)
        {
            tresc = zapis.Zapisz(kontekst);
            bledy = sprawdzanie.Sprawdz(tresc, regula.Value).Bledy;
        }

        var obowiazek = zestaw.Get(KsefRuleKeys.Obowiazek) is { IsSuccess: true, Value: var o } ? new ObowiazekKsefDto(o.ProgSprzedazyRoku, o.RokProgu, o.ProgSprzedazyMiesiaca) : null;
        var dto = new SprawdzenieKsefDto(
            regula.Value.KodSystemowy, kompletna && bledy.Count == 0,
            [.. problemy.Select(x => new ProblemKsefDto(x.Kod, KsefSupport.Tekst(translator, $"ksef.problem.{x.Kod}", x.Argumenty), x.Blokuje))],
            KsefSupport.Bledy(bledy, translator), obowiazek);
        return (dto, tresc, regula.Value);
    }
}

internal static class KsefSupport
{
    public static readonly Error BrakStruktury = Error.BusinessRule("ksef.brak_struktury", "Program nie zna struktury faktury KSeF obowiązującej w dniu wystawienia.");

    public static string Tekst(ITranslator t, string klucz, IReadOnlyDictionary<string, object?>? argumenty) => t.T(klucz, argumenty ?? new Dictionary<string, object?>());

    /// <summary>Komunikat walidatora XML lub XSD (po angielsku) dołączamy do opisu — wskazuje dokładną przyczynę.</summary>
    public static IReadOnlyList<BladPlikuKsefDto> Bledy(IReadOnlyList<BladPlikuFa> bledy, ITranslator t) =>
        [.. bledy.Select(b => new BladPlikuKsefDto(
            b.Kod, Tekst(t, $"ksef.plik.{b.Kod}", b.Argumenty) + (b.Szczegoly is { } s ? $" {s}" : string.Empty), b.Linia is > 0 ? b.Linia : null, b.Pozycja is > 0 ? b.Pozycja : null, b.Element))];

    public static string NazwaPliku(Faktura f) =>
        new string([.. (f.Numer ?? $"{f.TypDokumentu}-szkic").Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')]) + ".xml";
}

/// <summary>Czy fakturę da się wystawić w KSeF: braki w danych i niezgodności pliku ze schematem. Szkic też można sprawdzić.</summary>
[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record SprawdzFaktureKsef(Guid Id) : IQuery<SprawdzenieKsefDto>, ITenantScoped;

internal sealed class SprawdzFaktureKsefHandler(IFakturaRepository faktury, PlikFakturyKsef plik) : IRequestHandler<SprawdzFaktureKsef, Result<SprawdzenieKsefDto>>
{
    public async Task<Result<SprawdzenieKsefDto>> Handle(SprawdzFaktureKsef request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        var wynik = await plik.PrzygotujAsync(f, await plik.SrodowiskoAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : wynik.Value.Sprawdzenie;
    }
}

/// <summary>Plik XML wystawionej faktury w strukturze KSeF — tylko poprawny; braki opisuje <see cref="SprawdzFaktureKsef"/>.</summary>
[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record PobierzXmlFaktury(Guid Id) : IQuery<PlikKsefDto>, ITenantScoped;

internal sealed class PobierzXmlFakturyHandler(IFakturaRepository faktury, PlikFakturyKsef plik, IKsefRepository ksef) : IRequestHandler<PobierzXmlFaktury, Result<PlikKsefDto>>
{
    public async Task<Result<PlikKsefDto>> Handle(PobierzXmlFaktury request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        if (f.Status != StatusFaktury.Wystawiona)
        {
            return Error.BusinessRule("ksef.szkic", "Plik KSeF można pobrać dopiero po wystawieniu faktury.");
        }

        // Wysłana faktura ma archiwalną treść — późniejsza zmiana danych firmy (np. rachunku) nie może dać innego pliku.
        var srodowisko = await plik.SrodowiskoAsync(cancellationToken).ConfigureAwait(false);
        if (await ksef.AktywnaAsync(srodowisko, request.Id, cancellationToken).ConfigureAwait(false) is { } wysylka
            && await ksef.PlikAsync(wysylka.Id, RodzajPlikuKsef.Faktura, cancellationToken).ConfigureAwait(false) is { } archiwalny)
        {
            return new PlikKsefDto(archiwalny.Tresc, KsefSupport.NazwaPliku(f));
        }

        var wynik = await plik.PrzygotujAsync(f, srodowisko, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        return wynik.Value is { Sprawdzenie.Gotowa: true, Tresc: { } tresc }
            ? new PlikKsefDto(tresc, KsefSupport.NazwaPliku(f))
            : Error.BusinessRule("ksef.nie_gotowa", "Faktura nie spełnia wymogów KSeF — sprawdź listę braków.");
    }
}

internal sealed class KsefFakturyActionProvider : IActionProvider<FakturaDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (resource.Rodzaj == nameof(RodzajFaktury.Proforma))
        {
            yield break;
        }

        var baza = $"/api/v1/faktury/{resource.Id}/ksef";
        yield return new ActionDefinition(new ResourceAction("ksef_sprawdz", "ksef.akcja.sprawdz", "GET", baza), "faktury.odczyt");
        yield return new ActionDefinition(
            new ResourceAction("ksef_xml", "ksef.akcja.xml", "GET", $"{baza}/xml"), "faktury.odczyt", resource.Szkic ? "ksef.akcja.xml_szkic" : null);
        yield return new ActionDefinition(
            new ResourceAction("ksef_wyslij", "ksef.akcja.wyslij", "POST", $"{baza}/wyslij", Confirm: "ksef.akcja.wyslij_potwierdz"), "ksef.wysylka",
            resource.Szkic ? "ksef.akcja.wyslij_szkic" : null);
        yield return new ActionDefinition(
            new ResourceAction("ksef_offline", "ksef.akcja.wystaw_offline", "POST", $"{baza}/wystaw-offline"), "ksef.wysylka", resource.Szkic ? "ksef.akcja.wyslij_szkic" : null);
    }
}

internal sealed class KsefFakturyActionExtension : IActionResourceExtension
{
    public string ResourceCode => FakturySupport.TypZasobu;

    public IReadOnlyList<ActionDescriptor> Actions { get; } =
    [
        new("ksef_sprawdz", "ksef.akcja.sprawdz", "faktury.odczyt"),
        new("ksef_xml", "ksef.akcja.xml", "faktury.odczyt"),
        new("ksef_wyslij", "ksef.akcja.wyslij", "ksef.wysylka"),
        new("ksef_offline", "ksef.akcja.wystaw_offline", "ksef.wysylka"),
    ];
}
