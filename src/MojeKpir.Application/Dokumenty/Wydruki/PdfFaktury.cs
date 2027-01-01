using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Wydruki;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Application.Dokumenty.Wydruki;

public interface IUstawieniaWydrukowRepository
{
    void Add(UstawieniaWydrukow ustawienia);

    /// <summary>Obowiązująca wersja; <c>null</c> — firma nic nie zmieniała (wygląd domyślny).</summary>
    Task<UstawieniaWydrukow?> OstatnieAsync(CancellationToken cancellationToken);

    /// <summary>Wersje od najnowszej.</summary>
    Task<IReadOnlyList<UstawieniaWydrukow>> WersjeAsync(int limit, CancellationToken cancellationToken);

    Task<UstawieniaWydrukow?> WersjaAsync(int wersja, CancellationToken cancellationToken);
}

public sealed record PlikPdfDto(byte[] Tresc, string NazwaPliku);

/// <summary>Skąd wziąć kody KSeF na wydruk; <paramref name="Offline"/> — faktura offline czekająca na numer.</summary>
public sealed record WydrukKsef(WysylkaKsef Wysylka, FakturaOffline? Offline = null);

/// <summary>Składa wydruk faktury z danych dokumentu i ustawień firmy; ten sam zatwierdzony dokument i te same ustawienia dają ten sam plik.</summary>
internal sealed class PdfFakturyService(
    IPdfRenderer renderer, RejestrWydrukuFaktury rejestr, RejestrTypowDokumentow typy, IUstawieniaWydrukowRepository ustawienia, IFirmaRepository firmy,
    IRachunekFirmyRepository rachunki, IFieldEncryptor encryptor, ICustomFieldsService polaWlasne, IRuleSetResolver reguly, IZalacznikRepository zalaczniki,
    ZalacznikiContent tresci, ITranslator translator, TranslationCatalog jezyki,
    NumeryKsefFaktur numeryKsef, IKsefRepository wysylki, IKsefOfflineRepository offline, IKodQr kodQr, IOptions<KsefOptions> ksef, IBusinessCalendar kalendarz)
{
    public const int MaksymalnyRozmiarLogo = 1024 * 1024;

    /// <summary>Język wydruku: jawny, z ustawień firmy, a na końcu domyślny programu — nigdy język interfejsu użytkownika.</summary>
    public string Jezyk(string? jawny, WygladWydruku wyglad) => JezykObslugiwany(jawny) ? jawny! : JezykObslugiwany(wyglad.Jezyk) ? wyglad.Jezyk! : jezyki.DefaultLanguage;

    public bool JezykObslugiwany(string? kod) => kod is not null && jezyki.Languages.Any(l => string.Equals(l.Code, kod, StringComparison.OrdinalIgnoreCase));

    public async Task<WygladWydruku> WygladAsync(CancellationToken ct) => (await ustawienia.OstatnieAsync(ct).ConfigureAwait(false))?.Wyglad ?? WygladWydruku.Domyslny;

    public Task<PlikPdfDto> GenerujAsync(Faktura f, string? jezyk, DateOnly? duplikat, CancellationToken ct) => GenerujAsync(f, jezyk, duplikat, null, ct);

    /// <summary>Wydruk z kodami KSeF: ze wskazanej wysyłki, a domyślnie — gdy faktura jest w produkcyjnym KSeF albo wystawiono ją tam w trybie offline.</summary>
    public async Task<PlikPdfDto> GenerujAsync(Faktura f, string? jezyk, DateOnly? duplikat, WydrukKsef? zrodlo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(f);
        zrodlo ??= await ZProdukcjiAsync(f.Id.Value, ct).ConfigureAwait(false);
        var wysylka = zrodlo?.Wysylka;
        var odwolania = (await numeryKsef.OdwolaniaAsync(f, wysylka?.Srodowisko ?? SrodowiskoKsef.Produkcja, ct).ConfigureAwait(false))
            .Where(w => w.NumerKsef is not null).ToDictionary(w => w.NumerFaktury, w => w.NumerKsef!);
        var dto = await FakturaOdczyt.DtoAsync(f, polaWlasne, reguly, ct).ConfigureAwait(false);
        dto = dto with
        {
            Korekta = dto.Korekta is { } k ? k with { KorygowanyNumerKsef = k.KorygowanyNumerKsef ?? odwolania.GetValueOrDefault(k.KorygowanyNumer) } : null,
            Zamowienie = dto.Zamowienie is { } z ? z with { Zaliczki = [.. z.Zaliczki.Select(p => p with { NumerKsef = p.NumerKsef ?? odwolania.GetValueOrDefault(p.Numer) })] } : null,
        };
        var naWydruku = zrodlo is null ? null : KodyNaWydruku(zrodlo);
        return await GenerujAsync(dto, await WygladAsync(ct).ConfigureAwait(false), jezyk, duplikat, f.WystawionoO ?? f.UtworzonoO, ct, naWydruku).ConfigureAwait(false);
    }

    private async Task<WydrukKsef?> ZProdukcjiAsync(Guid fakturaId, CancellationToken ct)
    {
        if (await numeryKsef.PrzyjetaAsync(fakturaId, ct).ConfigureAwait(false) is { } przyjeta)
        {
            return new WydrukKsef(przyjeta);
        }

        return await offline.PoFakturzeAsync(SrodowiskoKsef.Produkcja, fakturaId, ct).ConfigureAwait(false) is { } f
            && await wysylki.WysylkaAsync(f.WysylkaId, ct).ConfigureAwait(false) is { } w ? new WydrukKsef(w, f) : null;
    }

    private KsefNaWydruku? KodyNaWydruku(WydrukKsef zrodlo)
    {
        var w = zrodlo.Wysylka;
        var adres = KodQrFaktury.Adres(w, ksef.Value);
        var testowe = w.Srodowisko == SrodowiskoKsef.Produkcja ? null : w.Srodowisko.ToString();
        return w is { NumerKsef: { } numer, DataNadania: { } nadano }
            ? new KsefNaWydruku(numer, kalendarz.ToBusinessDate(nadano), adres, kodQr.Png(adres), testowe)
            : zrodlo.Offline is { } o ? new KsefNaWydruku(null, null, adres, kodQr.Png(adres), testowe, o.AdresCertyfikatu, kodQr.Png(o.AdresCertyfikatu)) : null;
    }

#pragma warning disable CA1068 // parametr opcjonalny na końcu — wywołania bez KSeF (podgląd ustawień) zostają bez zmian
    public async Task<PlikPdfDto> GenerujAsync(
        FakturaDto f, WygladWydruku wyglad, string? jezyk, DateOnly? duplikat, DateTimeOffset data, CancellationToken ct, KsefNaWydruku? naWydruku = null)
#pragma warning restore CA1068
    {
        var t = translator.ForLanguage(Jezyk(jezyk, wyglad));
        var zestaw = await reguly.ForAsync(FakturySupport.DzienRegul(f.DataWystawienia, f.DataSprzedazy), ct).ConfigureAwait(false);
        var zagraniczne = FakturySupport.Transakcje(zestaw).Where(z => f.Pozycje.Any(p => p.StawkaVat == z.Kod)).ToList();
        var kasowa = zagraniczne.Count == 0
            && (await firmy.GetAsync(ct).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.KasowyVat, f.DataWystawienia)?.Wartosc == "tak";
        var kontekst = new KontekstWydrukuFaktury(f, t, wyglad)
        {
            NazwaTypu = typy.Znajdz(f.TypDokumentu) is { } typ ? t.T(typ.NazwaKlucz) : f.TypDokumentu,
            Duplikat = duplikat,
            Logo = wyglad.LogoZalacznikId is { } logo && await LogoAsync(logo, ct).ConfigureAwait(false) is { IsSuccess: true } l ? l.Value : null,
            Rachunek = await RachunekAsync(f.Waluta, ct).ConfigureAwait(false),
            MetodaKasowa = kasowa,
            Ksef = naWydruku,
            NumerSprzedawcyUe = zagraniczne.Any(z => z.WymagaNumeruVatUe),
            PolaWlasne = await PolaAsync(f, wyglad, t, ct).ConfigureAwait(false),
        };
        return new PlikPdfDto(renderer.Renderuj(rejestr.Zbuduj(kontekst, data)), NazwaPliku(f));
    }

    /// <summary>Treść logo po sprawdzeniu typu, rozmiaru i tego, czy obraz da się osadzić.</summary>
    public async Task<Result<byte[]>> LogoAsync(Guid zalacznikId, CancellationToken ct)
    {
        var blad = Error.Validation(
            "wydruki.logo", "Logo musi być załącznikiem firmy: obraz JPEG albo PNG do 1 MB.",
            new Dictionary<string, string[]> { ["logoZalacznikId"] = ["Wskaż obraz JPEG albo PNG do 1 MB dodany do firmy."] });
        if (await zalaczniki.GetAsync(new ZalacznikId(zalacznikId), ct).ConfigureAwait(false) is not { Usuniety: false } z
            || z.WlascicielTyp != FirmaWlascicielZalacznikow.TypWlasciciela
            || z.Wersje.FirstOrDefault(w => w.Numer == z.AktualnaWersja) is not { } wersja
            || wersja.StatusSkanu == StatusSkanu.Zainfekowany || wersja.Rozmiar > MaksymalnyRozmiarLogo
            || !FirmaWlascicielZalacznikow.Obrazy.Contains(wersja.TypTresci))
        {
            return blad;
        }

        var otwarty = await tresci.OtworzAsync(wersja, ct).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        await using var strumien = otwarty.Value;
        using var bufor = new MemoryStream();
        await strumien.CopyToAsync(bufor, ct).ConfigureAwait(false);
        var bajty = bufor.ToArray();
        return renderer.ObrazPoprawny(bajty) ? bajty : blad;
    }

    /// <summary>Rachunek w walucie faktury: domyślny, a gdy go nie ma — pierwszy; rachunek VAT nigdy (wpłata trafia na niego przez MPP z rachunku rozliczeniowego).</summary>
    public async Task<RachunekFirmyDto?> RachunekAsync(string waluta, CancellationToken ct)
    {
        var r = (await rachunki.ListAsync(ct).ConfigureAwait(false)).Where(x => x.Waluta == waluta && !x.RachunekVat).OrderByDescending(x => x.Domyslny).FirstOrDefault();
        return r is null ? null : await RachunkiSupport.ToDtoAsync(r, encryptor, ct).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<PoleWydruku>> PolaAsync(FakturaDto f, WygladWydruku wyglad, ITranslator t, CancellationToken ct)
    {
        if (wyglad.PolaWlasne is not { Count: > 0 } klucze || f.PolaWlasne is not { } wartosci)
        {
            return [];
        }

        await polaWlasne.PreloadAsync(FakturaPolaWlasne.EntityType, ct).ConfigureAwait(false);
        var definicje = polaWlasne.Loaded(FakturaPolaWlasne.EntityType);
        return [.. klucze
            .Select(k => (Definicja: definicje.FirstOrDefault(d => d.Klucz == k && !d.Wrazliwe), Wartosc: wartosci.TryGetValue(k, out var w) ? Tekst(w, t) : null))
            .Where(p => p is { Definicja: not null, Wartosc.Length: > 0 })
            .Select(p => new PoleWydruku(t.Label(p.Definicja!.Etykieta), p.Wartosc!))];
    }

    private static string? Tekst(FieldNode w, ITranslator t) => w.Kind switch
    {
        FieldKind.Text => w.GetString(),
        FieldKind.Number => w.TryGetDecimal(out var n) ? n.ToString(t.Culture) : null,
        FieldKind.True => t.T("wydruk.tak"),
        FieldKind.False => t.T("wydruk.nie"),
        FieldKind.List => string.Join(", ", w.EnumerateArray().Select(e => Tekst(e, t))),
        FieldKind.Map => string.Join(' ', w.EnumerateObject().Select(p => Tekst(p.Value, t))),
        _ => null,
    };

    private static string NazwaPliku(FakturaDto f) =>
        new string([.. (f.Numer ?? $"{f.TypDokumentu}-szkic").Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')]) + ".pdf";
}

/// <summary>Wydruk PDF faktury; szkic też można podejrzeć (z wyraźnym oznaczeniem), duplikat tylko dla wystawionej.</summary>
[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record PobierzPdfFaktury(Guid Id, string? Jezyk = null, bool Duplikat = false) : IQuery<PlikPdfDto>, ITenantScoped;

public sealed class PobierzPdfFakturyValidator : AbstractValidator<PobierzPdfFaktury>
{
    public PobierzPdfFakturyValidator() => RuleFor(x => x.Jezyk).MaximumLength(16);
}

internal sealed class PobierzPdfFakturyHandler(IFakturaRepository faktury, PdfFakturyService pdf, IBusinessCalendar kalendarz) : IRequestHandler<PobierzPdfFaktury, Result<PlikPdfDto>>
{
    public async Task<Result<PlikPdfDto>> Handle(PobierzPdfFaktury request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        if (request.Jezyk is not null && !pdf.JezykObslugiwany(request.Jezyk))
        {
            return WydrukiSupport.NieznanyJezyk;
        }

        if (request.Duplikat && f.Status != StatusFaktury.Wystawiona)
        {
            return Error.BusinessRule("faktura.duplikat_szkicu", "Duplikat można wydrukować tylko dla wystawionej faktury.");
        }

        return await pdf.GenerujAsync(f, request.Jezyk, request.Duplikat ? kalendarz.Today() : null, cancellationToken).ConfigureAwait(false);
    }
}

internal static class WydrukiSupport
{
    public const string TypZasobu = "ustawienia-wydrukow";

    private static readonly string[] PolaSzablonu = ["numer", "data", "termin", "kwota", "sprzedawca", "nabywca"];

    public static readonly Error NieznanyJezyk = Error.Validation(
        "wydruki.jezyk", "Program nie ma tłumaczenia na ten język.", new Dictionary<string, string[]> { ["jezyk"] = ["Wybierz język z listy."] });

    /// <summary>Podstawia pola <c>{numer}</c>, <c>{data}</c>, <c>{termin}</c>, <c>{kwota}</c>, <c>{sprzedawca}</c>, <c>{nabywca}</c>; nieznane zostają bez zmian.</summary>
    public static string Podstaw(string szablon, FakturaDto f, ITranslator t)
    {
        var k = new KontekstWydrukuFaktury(f, t, WygladWydruku.Domyslny);
        (string Pole, string? Wartosc)[] pola =
        [
            ("{numer}", f.Numer), ("{data}", KontekstWydrukuFaktury.Data(f.DataWystawienia)),
            ("{termin}", f.TerminPlatnosci is { } d ? KontekstWydrukuFaktury.Data(d) : "—"), ("{kwota}", k.KwotaZWaluta(f.BruttoRazem)),
            ("{sprzedawca}", f.Sprzedawca?.Nazwa), ("{nabywca}", f.Nabywca?.Nazwa),
        ];
        return System.Text.RegularExpressions.Regex.Replace(
            szablon, @"\{[a-z]+\}", m => Array.Find(pola, p => p.Pole == m.Value) is { Pole: not null } p ? p.Wartosc ?? string.Empty : m.Value,
            System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }

    /// <summary>Szablon firmy (wielojęzyczny) albo domyślny z katalogu tłumaczeń — już z podstawionymi danymi faktury.</summary>
    public static string Tekst(string? szablon, string kluczDomyslny, FakturaDto f, ITranslator t) =>
        Podstaw(string.IsNullOrWhiteSpace(szablon) ? Domyslny(kluczDomyslny, t) : t.Label(szablon), f, t);

    // Pola szablonu podajemy jako argumenty o tych samych nazwach, aby domyślny tekst wrócił z katalogu nienaruszony.
    private static string Domyslny(string klucz, ITranslator t) => t.T(
        klucz, PolaSzablonu.ToDictionary(p => p, p => (object?)$"{{{p}}}"));
}

/// <summary>Firma jako właściciel plików: logo na wydrukach (JPEG albo PNG).</summary>
internal sealed class FirmaWlascicielZalacznikow(IFirmaRepository firmy) : IWlascicielZalacznika
{
    public const string TypWlasciciela = "firma";

    public static readonly IReadOnlySet<string> Obrazy = new HashSet<string>([MagicBytesDetector.Jpeg, MagicBytesDetector.Png], StringComparer.Ordinal);

    public string Typ => TypWlasciciela;

    public string Nazwa => "Firma";

    public string UprawnienieOdczytu => "firma.odczyt";

    public string UprawnienieZapisu => "firma.edycja";

    public IReadOnlySet<string> DozwoloneTypyTresci => Obrazy;

    public async Task<bool> IstniejeAsync(Guid id, CancellationToken cancellationToken) =>
        (await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.Id.Value == id;

    public string? SciezkaUi(Guid id) => "/firma/wydruki";
}
