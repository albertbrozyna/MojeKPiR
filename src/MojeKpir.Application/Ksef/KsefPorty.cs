using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>Adresy i dopuszczenie jednego środowiska KSeF na tej instalacji.</summary>
public sealed class SrodowiskoKsefOptions
{
    /// <summary>Czy firmy mogą wybrać to środowisko.</summary>
    public bool Dozwolone { get; set; }

    public string AdresApi { get; set; } = string.Empty;

    /// <summary>Adres stron weryfikacji faktury z kodu QR.</summary>
    public string AdresQr { get; set; } = string.Empty;
}

/// <summary>
/// Konfiguracja <c>Ksef</c> (operator instancji). Domyślnie wysyłka jest wyłączona, a po jej włączeniu produkcję trzeba dopuścić osobno. Adresy: <c>srodowiska.md</c> i
/// <c>kody-qr.md</c> dokumentacji KSeF 2.0 (V-06).
/// </summary>
public sealed class KsefOptions
{
    public const string Section = "Ksef";

    /// <summary>Wyłącznik wysyłki: bez niego program nie otwiera sesji i nie przesyła faktur, także gdy działa pobieranie.</summary>
    public bool WysylkaWlaczona { get; set; }

    /// <summary>Wyłącznik pobierania faktur zakupu, niezależny od wysyłki. Gdy oba są wyłączone, żadne żądanie nie opuszcza programu.</summary>
    public bool PobieranieWlaczone { get; set; }

    public PobieranieKsefOptions Pobieranie { get; set; } = new();

    /// <summary>Atrapa serwera KSeF w pamięci programu — do demonstracji i testów; niedozwolona w środowisku Production i razem z produkcją KSeF.</summary>
    public bool Atrapa { get; set; }

    public SrodowiskoKsefOptions Test { get; set; } = new()
    {
        Dozwolone = true, AdresApi = "https://api-test.ksef.mf.gov.pl/v2/", AdresQr = "https://qr-test.ksef.mf.gov.pl",
    };

    public SrodowiskoKsefOptions Demo { get; set; } = new()
    {
        Dozwolone = true, AdresApi = "https://api-demo.ksef.mf.gov.pl/v2/", AdresQr = "https://qr-demo.ksef.mf.gov.pl",
    };

    public SrodowiskoKsefOptions Produkcja { get; set; } = new()
    {
        Dozwolone = false, AdresApi = "https://api.ksef.mf.gov.pl/v2/", AdresQr = "https://qr.ksef.mf.gov.pl",
    };

    public string Cron { get; set; } = "0 * * * * ?";

    /// <summary>Limit KSeF: 30 faktur na minutę w sesji interaktywnej.</summary>
    public int MaksNaPrzebieg { get; set; } = 25;

    public int MaksProb { get; set; } = 12;

    public TimeSpan BackoffPodstawa { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan BackoffMaks { get; set; } = TimeSpan.FromHours(1);

    public int TimeoutSekundy { get; set; } = 30;

    /// <summary>Pilnowanie terminów faktur offline. Działa także przy wyłączonej wysyłce, bo niczego nie wysyła.</summary>
    public string OfflineCron { get; set; } = "30 0/5 * * * ?";

    /// <summary>Tyle czasu od wystawienia faktury offline program próbuje dosłać ją sam, zanim zacznie przypominać o terminie.</summary>
    public TimeSpan OfflineAlarmPo { get; set; } = TimeSpan.FromHours(2);

    /// <summary>Ile dni roboczych przed terminem JPK kalendarz przypomina o uzgodnieniu miesiąca z KSeF.</summary>
    public int UzgodnienieDniPrzedTerminem { get; set; } = 5;

    public SrodowiskoKsefOptions Dla(SrodowiskoKsef srodowisko) => srodowisko switch
    {
        SrodowiskoKsef.Test => Test,
        SrodowiskoKsef.Demo => Demo,
        SrodowiskoKsef.Produkcja => Produkcja,
        _ => throw new ArgumentOutOfRangeException(nameof(srodowisko)),
    };

    public IReadOnlyList<SrodowiskoKsef> Dozwolone => [.. Enum.GetValues<SrodowiskoKsef>().Where(s => Dla(s).Dozwolone)];

    /// <summary>Odstęp przed kolejną próbą: podwajany, z losowym rozrzutem do 20%, żeby wysyłki po awarii nie ruszyły jednocześnie.</summary>
    public TimeSpan Odstep(int proby, double los)
    {
        var podstawa = Math.Min(BackoffPodstawa.TotalSeconds * Math.Pow(2, Math.Clamp(proby, 0, 20)), BackoffMaks.TotalSeconds);
        return TimeSpan.FromSeconds(podstawa * (1 + (0.2 * Math.Clamp(los, 0, 1))));
    }
}

public enum RodzajBleduKsef
{
    /// <summary>Brak odpowiedzi, przekroczony czas albo błąd serwera: żądanie mogło zostać wykonane.</summary>
    Niepewny = 1,

    /// <summary>Limit żądań (429): żądanie na pewno nie zostało wykonane.</summary>
    Limit = 2,

    /// <summary>Odrzucone poświadczenie albo brak uprawnień (401, 403, błąd uwierzytelnienia).</summary>
    Uwierzytelnienie = 3,

    /// <summary>KSeF odmówił wykonania żądania (4xx).</summary>
    Odmowa = 4,
}

/// <summary>Błąd KSeF bez treści faktury i bez poświadczeń. <paramref name="Kod"/> — kod wyjątku KSeF albo stanu HTTP.</summary>
public sealed record BladKsef(RodzajBleduKsef Rodzaj, int? Kod, string Opis, TimeSpan? PonowPo = null);

public sealed record WynikKsef<T>(T? Wartosc, BladKsef? Blad)
{
    public static implicit operator WynikKsef<T>(T wartosc) => new(wartosc, null);

    public static implicit operator WynikKsef<T>(BladKsef blad) => new(default, blad);
}

public sealed record StatusKsef(int Kod, string? Opis);

/// <summary>Sesja otwarta w tym przebiegu; klucz szyfrujący żyje tylko w pamięci adaptera i znika razem z sesją.</summary>
public interface ISesjaRoboczaKsef : IDisposable
{
    string Referencja { get; }

    DateTimeOffset WaznaDo { get; }
}

/// <summary>Stan faktury w sesji. <paramref name="Skrot"/> — SHA-256 pliku (Base64).</summary>
public sealed record FakturaWSesjiKsef(
    string Referencja, string Skrot, StatusKsef Status, string? NumerKsef = null, DateTimeOffset? DataNadania = null, bool Offline = false,
    string? PierwotnaSesja = null, string? PierwotnyNumerKsef = null);

/// <summary>
/// Plik faktury z deklaracją trybu: <paramref name="Offline"/> — <c>offlineMode</c>, <paramref name="SkrotKorygowanej"/> — <c>hashOfCorrectedInvoice</c> korekty technicznej.
/// </summary>
public sealed record PlikDoWyslaniaKsef(byte[] Tresc, bool Offline = false, string? SkrotKorygowanej = null);

/// <summary>
/// Brama KSeF 2.0. Adapter sam odszyfrowuje poświadczenie i pilnuje tokenów dostępu — warstwa aplikacji nigdy ich nie widzi. Metody nie rzucają wyjątków sieci:
/// każdy skutek opisuje <see cref="BladKsef"/>.
/// </summary>
public interface IKsefGateway
{
    /// <summary>Pełne uwierzytelnienie od nowa (bez pamięci tokenów).</summary>
    Task<WynikKsef<bool>> SprawdzAsync(PolaczenieKsef polaczenie, CancellationToken cancellationToken);

    Task<WynikKsef<ISesjaRoboczaKsef>> OtworzSesjeAsync(PolaczenieKsef polaczenie, FormularzKsef formularz, CancellationToken cancellationToken);

    /// <summary>Przesyła plik; wynik to numer referencyjny faktury w sesji. Nigdy nie ponawia samodzielnie.</summary>
    Task<WynikKsef<string>> WyslijFaktureAsync(PolaczenieKsef polaczenie, ISesjaRoboczaKsef sesja, PlikDoWyslaniaKsef plik, CancellationToken cancellationToken);

    Task<WynikKsef<bool>> ZamknijSesjeAsync(PolaczenieKsef polaczenie, string sesja, CancellationToken cancellationToken);

    Task<WynikKsef<StatusKsef>> StatusSesjiAsync(PolaczenieKsef polaczenie, string sesja, CancellationToken cancellationToken);

    Task<WynikKsef<IReadOnlyList<FakturaWSesjiKsef>>> FakturySesjiAsync(PolaczenieKsef polaczenie, string sesja, CancellationToken cancellationToken);

    Task<WynikKsef<FakturaWSesjiKsef>> StatusFakturyAsync(PolaczenieKsef polaczenie, string sesja, string faktura, CancellationToken cancellationToken);

    Task<WynikKsef<byte[]>> PobierzUpoAsync(PolaczenieKsef polaczenie, string sesja, string faktura, CancellationToken cancellationToken);
}

/// <summary>Poświadczenie podane przez użytkownika: token albo certyfikat (PKCS#12, lub PEM/DER z osobnym kluczem).</summary>
public sealed record DanePoswiadczeniaKsef(MetodaKsef Metoda, [property: Wrazliwe] string? Token, [property: Wrazliwe] byte[]? Certyfikat, [property: Wrazliwe] byte[]? Klucz, [property: Wrazliwe] string? Haslo)
{
    public override string ToString() => $"DanePoswiadczeniaKsef {{ Metoda = {Metoda} }}";
}

/// <summary>Sprawdza i szyfruje poświadczenie (DEK firmy); jawna postać nie opuszcza adaptera.</summary>
public interface ISejfKsef
{
    Task<Result<(string Szyfrogram, OpisPoswiadczeniaKsef Opis)>> ZabezpieczAsync(
        DanePoswiadczeniaKsef dane, TenantId tenant, PolaczenieKsefId polaczenie, CancellationToken cancellationToken);
}

/// <summary>Kod QR jako obraz PNG.</summary>
public interface IKodQr
{
    byte[] Png(string tresc);
}

public sealed record KryteriaWysylekKsef(StatusWysylkiKsef? Status, Guid? FakturaId, int Pominiecie, int Limit);

public interface IKsefRepository
{
    void Add(PolaczenieKsef polaczenie);

    void Remove(PolaczenieKsef polaczenie);

    Task<PolaczenieKsef?> PolaczenieAsync(CancellationToken cancellationToken);

    void Add(WysylkaKsef wysylka);

    void Add(PlikKsef plik);

    void Add(SesjaKsef sesja);

    Task<WysylkaKsef?> WysylkaAsync(WysylkaKsefId id, CancellationToken cancellationToken);

    /// <summary>Od najnowszej; o jeden wiersz więcej niż limit, gdy są następne.</summary>
    Task<IReadOnlyList<WysylkaKsef>> SzukajAsync(KryteriaWysylekKsef kryteria, CancellationToken cancellationToken);

    /// <summary>Nieodrzucone wysyłki faktur o podanych numerach (własnych, nadanych przez firmę).</summary>
    Task<IReadOnlyList<WysylkaKsef>> AktywneAsync(SrodowiskoKsef srodowisko, IReadOnlyCollection<string> numeryFaktur, CancellationToken cancellationToken);

    Task<WysylkaKsef?> AktywnaAsync(SrodowiskoKsef srodowisko, Guid fakturaId, CancellationToken cancellationToken);

    /// <summary>Wysyłki, którymi program ma się teraz zająć — najpilniejsze najpierw.</summary>
    Task<IReadOnlyList<WysylkaKsef>> DoObslugiAsync(SrodowiskoKsef srodowisko, DateTimeOffset teraz, int limit, CancellationToken cancellationToken);

    Task<bool> CzyWTokuAsync(CancellationToken cancellationToken);

    Task<PlikKsef?> PlikAsync(WysylkaKsefId wysylka, RodzajPlikuKsef rodzaj, CancellationToken cancellationToken);

    Task<IReadOnlyList<SesjaKsef>> SesjeAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Sesje, których końcowego stanu jeszcze nie znamy, otwarte przed podaną chwilą.</summary>
    Task<IReadOnlyList<SesjaKsef>> SesjeNiezakonczoneAsync(SrodowiskoKsef srodowisko, DateTimeOffset przed, int limit, CancellationToken cancellationToken);
}
