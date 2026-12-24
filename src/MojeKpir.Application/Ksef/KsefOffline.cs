using System.Globalization;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Xml;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>Certyfikat z kluczem podany przez użytkownika (PKCS#12, lub PEM/DER z osobnym kluczem).</summary>
public sealed record DaneCertyfikatuOffline([property: Wrazliwe] byte[] Certyfikat, [property: Wrazliwe] byte[]? Klucz, [property: Wrazliwe] string? Haslo)
{
    public override string ToString() => nameof(DaneCertyfikatuOffline);
}

/// <summary>Certyfikat offline po sprawdzeniu i zaszyfrowaniu.</summary>
public sealed record ZabezpieczonyCertyfikatOffline(string NumerSeryjny, string Szyfrogram, OpisPoswiadczeniaKsef Opis);

/// <summary>Certyfikat KSeF typu Offline: sprawdzenie, szyfrowanie kluczem firmy i podpis. Klucz prywatny nie opuszcza adaptera.</summary>
public interface ISejfCertyfikatuOffline
{
    /// <summary>Odrzuca certyfikat innego rodzaju niż Offline (<c>keyUsage</c>), z niezgodnym kluczem albo z algorytmem spoza dokumentacji.</summary>
    Task<Result<ZabezpieczonyCertyfikatOffline>> ZabezpieczAsync(DaneCertyfikatuOffline dane, TenantId tenant, CertyfikatOfflineKsefId id, CancellationToken cancellationToken);

    /// <summary>Podpis tekstu w Base64URL: RSASSA-PSS (SHA-256, sól 32 bajty) albo ECDSA P-256 w zapisie R || S (<c>kody-qr.md</c>).</summary>
    Task<string> PodpiszAsync(CertyfikatOfflineKsef certyfikat, string tekst, CancellationToken cancellationToken);
}

public sealed record KryteriaFakturOffline(StatusFakturyOffline? Status, int Pominiecie, int Limit);

public interface IKsefOfflineRepository
{
    void Add(CertyfikatOfflineKsef certyfikat);

    void Remove(CertyfikatOfflineKsef certyfikat);

    void Add(KomunikatKsef komunikat);

    void Add(FakturaOffline faktura);

    Task<CertyfikatOfflineKsef?> CertyfikatAsync(SrodowiskoKsef srodowisko, CancellationToken cancellationToken);

    /// <summary>Od najnowszego, także unieważnione.</summary>
    Task<IReadOnlyList<KomunikatKsef>> KomunikatyAsync(CancellationToken cancellationToken);

    Task<KomunikatKsef?> KomunikatAsync(KomunikatKsefId id, CancellationToken cancellationToken);

    /// <summary>Czy faktura offline ma ten komunikat za podstawę trybu.</summary>
    Task<bool> KomunikatUzytyAsync(KomunikatKsefId id, CancellationToken cancellationToken);

    Task<FakturaOffline?> FakturaAsync(FakturaOfflineId id, CancellationToken cancellationToken);

    Task<FakturaOffline?> PoFakturzeAsync(SrodowiskoKsef srodowisko, Guid fakturaId, CancellationToken cancellationToken);

    /// <summary>Od najbliższego terminu; o jeden wiersz więcej niż limit, gdy są następne. Z wysyłką, do odczytu.</summary>
    Task<IReadOnlyList<(FakturaOffline Faktura, WysylkaKsef Wysylka)>> SzukajAsync(KryteriaFakturOffline kryteria, CancellationToken cancellationToken);

    /// <summary>Wszystkie jeszcze nieprzyjęte, śledzone razem z bieżącą wysyłką.</summary>
    Task<IReadOnlyList<(FakturaOffline Faktura, WysylkaKsef Wysylka)>> NiezakonczoneAsync(CancellationToken cancellationToken);

    /// <summary>Liczba faktur z terminem dosłania w przedziale i liczba tych, których jeszcze nie przesłano.</summary>
    Task<IReadOnlyList<(DateOnly Termin, int Razem, int Nieprzeslane)>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken);
}

/// <summary>KOD II: adres weryfikacji certyfikatu wystawcy (<c>kody-qr.md</c>, 2026-12-24, V-06).</summary>
public static class KodCertyfikatu
{
    public const string PodpisPodKodemFaktury = "OFFLINE";
    public const string PodpisPodKodemCertyfikatu = "CERTYFIKAT";

    /// <summary>Część adresu, którą się podpisuje: bez <c>https://</c> i bez końcowego ukośnika.</summary>
    public static string DoPodpisu(WysylkaKsef w, string nipKontekstu, string numerSeryjny, KsefOptions o)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(o);
        var adres = new Uri(o.Dla(w.Srodowisko).AdresQr);
        var poczatek = (adres.Authority + adres.AbsolutePath).TrimEnd('/');
        return $"{poczatek}/certificate/Nip/{nipKontekstu}/{w.NipSprzedawcy}/{numerSeryjny}/{KodQrFaktury.SkrotBase64Url(w)}";
    }
}

/// <summary>Terminy, stany i KOD II faktur offline — wspólne dla komend, zadania w tle i procesora wysyłek.</summary>
internal sealed class ObslugaOffline(
    IKsefOfflineRepository offline, ISejfCertyfikatuOffline sejf, IRuleSetResolver reguly, DniWolneKatalog dniWolne, IBusinessCalendar kalendarz, TimeProvider time, IOptions<KsefOptions> options)
{
    public async Task<Result<RegulaOffline>> RegulaAsync(DateOnly dzien, CancellationToken ct)
    {
        var regula = (await reguly.ForAsync(dzien, ct).ConfigureAwait(false)).Get(KsefRuleKeys.Offline);
        return regula.IsFailure ? KsefOfflineSupport.BrakReguly : regula;
    }

    public WynikTerminuDoslania Termin(TrybOfflineKsef tryb, DateOnly data, KomunikatKsef? podstawa, IReadOnlyList<KomunikatKsef> komunikaty, RegulaOffline regula) =>
        TerminDoslania.Policz(tryb, data, podstawa, komunikaty, regula.Dni(), dniWolne.CzyWolny);

    /// <summary>Ważny certyfikat dla środowiska.</summary>
    public async Task<Result<CertyfikatOfflineKsef>> CertyfikatAsync(SrodowiskoKsef srodowisko, CancellationToken ct)
    {
        if (await offline.CertyfikatAsync(srodowisko, ct).ConfigureAwait(false) is not { } certyfikat)
        {
            return KsefOfflineSupport.BrakCertyfikatu;
        }

        var wazny = certyfikat.Wazny(time.GetUtcNow());
        return wazny.IsFailure ? wazny.Error : certyfikat;
    }

    public async Task<string> AdresCertyfikatuAsync(CertyfikatOfflineKsef certyfikat, WysylkaKsef w, string nipKontekstu, CancellationToken ct)
    {
        var tekst = KodCertyfikatu.DoPodpisu(w, nipKontekstu, certyfikat.NumerSeryjny, options.Value);
        return $"https://{tekst}/{await sejf.PodpiszAsync(certyfikat, tekst, ct).ConfigureAwait(false)}";
    }

    /// <summary>Przelicza stan jednej faktury; zwolnienie z obowiązku zatrzymuje jej wysyłkę, a cofnięcie zwolnienia ją wznawia.</summary>
    public void Odswiez(FakturaOffline f, WysylkaKsef w, IReadOnlyList<KomunikatKsef> komunikaty, RegulaOffline regula)
    {
        var podstawa = f.KomunikatId is { } id ? komunikaty.Single(k => k.Id == id) : null;
        var bylaZwolniona = f.Status == StatusFakturyOffline.Zwolniona;
        f.Odswiez(w, Termin(f.Tryb, f.DataWystawienia, podstawa, komunikaty, regula), DzienPrzeslania(w), kalendarz.Today());
        var zwolniona = f.Status == StatusFakturyOffline.Zwolniona;
        if (zwolniona && w is { PrzedPrzeslaniem: true, Status: StatusWysylkiKsef.Oczekuje })
        {
            w.ZwolnijZDoslania();
        }
        else if (bylaZwolniona && !zwolniona && w is { PrzedPrzeslaniem: true, Status: StatusWysylkiKsef.Wstrzymana })
        {
            w.Ponow(time.GetUtcNow());
        }
    }

    /// <summary>
    /// Przelicza wszystkie faktury, których KSeF jeszcze nie przyjął. Zmiany zapisuje wywołujący; <paramref name="zmieniony"/> — komunikat, którego nowej wersji nie ma jeszcze w bazie.
    /// </summary>
    public async Task<IReadOnlyList<(FakturaOffline Faktura, WysylkaKsef Wysylka)>> OdswiezWszystkieAsync(CancellationToken ct, KomunikatKsef? zmieniony = null)
    {
        var faktury = await offline.NiezakonczoneAsync(ct).ConfigureAwait(false);
        if (faktury.Count == 0)
        {
            return faktury;
        }

        var komunikaty = await offline.KomunikatyAsync(ct).ConfigureAwait(false);
        if (zmieniony is not null)
        {
            komunikaty = [.. komunikaty.Where(k => k.Id != zmieniony.Id), zmieniony];
        }

        foreach (var (f, w) in faktury)
        {
            if (await RegulaAsync(f.DataWystawienia, ct).ConfigureAwait(false) is { IsSuccess: true, Value: var regula })
            {
                Odswiez(f, w, komunikaty, regula);
            }
        }

        return faktury;
    }

    /// <summary>Dzień odebrania pliku przez KSeF. Rozpoznany duplikat ma datę nadania z pierwotnego przesłania, wcześniejszą niż ostatnia próba.</summary>
    private DateOnly? DzienPrzeslania(WysylkaKsef w)
    {
        DateTimeOffset? chwila = w.DataNadania is { } nadano && (w.PrzeslanoO is not { } p || nadano < p) ? nadano : w.PrzeslanoO;
        return chwila is { } c ? kalendarz.ToBusinessDate(c) : null;
    }
}

/// <summary>
/// Korekta techniczna nie może zmieniać treści faktury (<c>korekta-techniczna.md</c>) — porównujemy pola merytoryczne obu plików: strony, daty, numer, kwoty, stawki, pozycje i rachunek.
/// </summary>
internal static class TrescFaktury
{
    private static readonly HashSet<string> Pola = ["NIP", "Nazwa", "KodWaluty", "RodzajFaktury", "NrRB", "NrFaKorygowanej", "NrKSeFFaKorygowanej", "NrKSeFFaZaliczkowej", "Termin"];

    public static bool TaSama(byte[] pierwszy, byte[] drugi) => Odczytaj(pierwszy).SequenceEqual(Odczytaj(drugi));

    private static List<(string Pole, string Wartosc)> Odczytaj(byte[] plik)
    {
        using var strumien = new MemoryStream(plik, writable: false);
        return [.. BezpiecznyXml.Wczytaj(strumien, 5_000_000).Descendants().Where(Merytoryczne).Select(e => (e.Name.LocalName, Znormalizowana(e.Value)))];
    }

    private static bool Merytoryczne(XElement e) => !e.HasElements && (e.Name.LocalName.StartsWith("P_", StringComparison.Ordinal) || Pola.Contains(e.Name.LocalName));

    private static string Znormalizowana(string wartosc) =>
        decimal.TryParse(wartosc, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var liczba)
            ? (liczba / 1.000000000000000000000000000m).ToString(CultureInfo.InvariantCulture)
            : wartosc.Trim();
}

internal static class KsefOfflineSupport
{
    public const string TypFaktury = "ksef-faktura-offline";
    public const string TypStanu = "ksef-offline";
    public const string TypKomunikatu = "ksef-komunikat";

    public static readonly Error NieIstnieje = Error.NotFound("ksef.offline_nie_istnieje", "Faktura offline nie istnieje.");
    public static readonly Error KomunikatNieIstnieje = Error.NotFound("ksef.komunikat_nie_istnieje", "Komunikat nie istnieje.");
    public static readonly Error BrakReguly = Error.BusinessRule("ksef.offline_brak_reguly", "Program nie zna zasad wystawiania faktur offline w tym dniu.");
    public static readonly Error BrakCertyfikatu = Error.BusinessRule("ksef.offline_brak_certyfikatu", "Dodaj certyfikat KSeF typu Offline — bez niego nie powstanie KOD II.");
}
