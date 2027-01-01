using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kontrahenci.Weryfikacje;

public enum TrybWeryfikacji
{
    /// <summary>Bez połączeń z usługami; wolno użyć tylko zapamiętanych odpowiedzi.</summary>
    Offline = 0,
    Online = 1,
}

/// <summary>Adres usługi i zasady połączenia. Adres pochodzi wyłącznie z konfiguracji instancji.</summary>
public abstract class UslugaOptions
{
    public string BaseUrl { get; set; } = string.Empty;

    public TrybWeryfikacji Tryb { get; set; } = TrybWeryfikacji.Offline;

    public int TimeoutSeconds { get; set; } = 10;

    public int MaksPonowien { get; set; } = 1;

    public int OpoznieniePonowieniaMs { get; set; } = 400;

    public int BezpiecznikProgBledow { get; set; } = 5;

    public int BezpiecznikPrzerwaSekundy { get; set; } = 120;

    /// <summary>Jak długo odpowiedź na bieżący dzień zastępuje nowe zapytanie. Po północy odpowiedź jest zawsze pobierana od nowa.</summary>
    public int CacheMinuty { get; set; } = 240;
}

/// <summary>Wykaz podatników VAT (sekcja <c>BialaLista</c>). Limity dobowe wg MF — źródła w ADR-095.</summary>
public sealed class BialaListaOptions : UslugaOptions
{
    public const string Section = "BialaLista";

    public BialaListaOptions() => BaseUrl = "https://wykazpodatnikowvat.mf.gov.pl/";

    /// <summary>Metoda <c>search</c> (dane podmiotu).</summary>
    public int LimitDanychPodmiotu { get; set; } = 100;

    /// <summary>Metoda <c>check</c> (rachunek).</summary>
    public int LimitRachunkow { get; set; } = 5000;

    /// <summary>Metoda <c>status</c> (API WL2).</summary>
    public int LimitStatusow { get; set; } = 50_000;

    /// <summary>Codzienne sprawdzanie rachunków kontrahentów, którym firma jest winna pieniądze, i rachunków jeszcze niesprawdzonych.</summary>
    public bool CodzienneSprawdzanie { get; set; } = true;

    public string CodzienneSprawdzanieCron { get; set; } = "0 17 5 * * ?";

    /// <summary>Najwyżej tyle rachunków jednej firmy w jednym przebiegu.</summary>
    public int MaksRachunkowFirmy { get; set; } = 200;

    public int PrzechowujOdpowiedziDni { get; set; } = 30;
}

/// <summary>VIES Komisji Europejskiej (sekcja <c>Vies</c>).</summary>
public sealed class ViesOptions : UslugaOptions
{
    public const string Section = "Vies";

    public ViesOptions() => BaseUrl = "https://ec.europa.eu/taxation_customs/vies/rest-api/";

    /// <summary>
    /// VIES zwraca identyfikator zapytania tylko temu, kto poda własny numer. Włączenie wysyła numer VAT UE firmy do Komisji przy każdym sprawdzeniu.
    /// </summary>
    public bool PrzekazujNumerFirmy { get; set; }

    public int LimitDobowy { get; set; } = 1000;
}

public sealed record StatusWykazu(string Status, string? IdentyfikatorZapytania, string? CzasZrodla)
{
    public const string Czynny = "Czynny";
    public const string Zwolniony = "Zwolniony";
    public const string Niezarejestrowany = "Niezarejestrowany";
    public const string NieFiguruje = "NieFiguruje";
}

public sealed record RachunekWykazu(bool Przypisany, string? IdentyfikatorZapytania, string? CzasZrodla);

/// <summary>Dane podmiotu do podpowiedzi; bez osób (reprezentanci, wspólnicy, PESEL), których program nie odczytuje.</summary>
public sealed record PodmiotWykazu(bool Znaleziony, string? Nazwa, string? Status, string? Regon, string? Adres, string? IdentyfikatorZapytania, string? CzasZrodla);

public sealed record NumerVies(bool Wazny, string? Nazwa, string? Adres, string? IdentyfikatorZapytania, string? CzasZrodla);

/// <summary>Wykaz podatników VAT. Porażka to zawsze brak odpowiedzi (<see cref="WeryfikacjeBledy"/>), nigdy „nie ma w wykazie”.</summary>
public interface IBialaListaVatClient
{
    Task<Result<StatusWykazu>> SprawdzNipAsync(string nip, DateOnly dzien, CancellationToken cancellationToken);

    Task<Result<RachunekWykazu>> SprawdzRachunekAsync(string nip, string nrb, DateOnly dzien, CancellationToken cancellationToken);

    Task<Result<PodmiotWykazu>> PobierzDanePodmiotuAsync(string nip, DateOnly dzien, CancellationToken cancellationToken);
}

public interface IViesClient
{
    Task<Result<NumerVies>> SprawdzNumerAsync(NumerVatUe numer, NumerVatUe? pytajacy, CancellationToken cancellationToken);
}

/// <summary>Powody braku odpowiedzi. Kod trafia do dowodu sprawdzenia.</summary>
public static class WeryfikacjeBledy
{
    public static readonly Error Niedostepna = Error.BusinessRule("weryfikacja.niedostepna", "Usługa nie odpowiedziała. Nic z tego nie wynika o kontrahencie — spróbuj później.");
    public static readonly Error Odrzucona = Error.BusinessRule("weryfikacja.odrzucona", "Usługa odrzuciła zapytanie. Nic z tego nie wynika o kontrahencie.");
    public static readonly Error Limit = Error.BusinessRule("weryfikacja.limit", "Dzienny limit zapytań do usługi jest wyczerpany.");
    public static readonly Error Wylaczona = Error.BusinessRule("weryfikacja.wylaczona", "Połączenie z tą usługą jest wyłączone w konfiguracji programu.");
}

public sealed record OdpowiedzZapamietana<T>(T Dane, DateOnly Dzien, DateTimeOffset PobranoO);

/// <summary>
/// Pamięć odpowiedzi i licznik zapytań wspólne dla instancji (dane publiczne, bez firmy). Zapis jest niezależny od transakcji żądania:
/// wycofanie komendy nie cofa zużytego limitu ani odpowiedzi.
/// </summary>
public interface IWeryfikacjeMagazyn
{
    /// <summary>Ostatnia odpowiedź na dany dzień albo wcześniejszy.</summary>
    Task<OdpowiedzZapamietana<T>?> OstatniaAsync<T>(string usluga, string klucz, DateOnly dzien, CancellationToken cancellationToken)
        where T : class;

    Task ZapiszAsync<T>(string usluga, string klucz, OdpowiedzZapamietana<T> odpowiedz, CancellationToken cancellationToken)
        where T : class;

    /// <summary>Zajmuje jedno zapytanie z dziennego limitu; <c>false</c> — limit wyczerpany.</summary>
    Task<bool> ZajmijZapytanieAsync(string usluga, DateOnly dzis, int limit, CancellationToken cancellationToken);

    Task WyczerpLimitAsync(string usluga, DateOnly dzis, int limit, CancellationToken cancellationToken);

    Task UsunStarszeAsync(DateOnly przed, CancellationToken cancellationToken);
}

public interface IWeryfikacjaKontrahentaRepository
{
    void Add(WeryfikacjaKontrahenta weryfikacja);

    /// <summary>Od najnowszych.</summary>
    Task<IReadOnlyList<WeryfikacjaKontrahenta>> ListAsync(KontrahentId kontrahentId, int limit, CancellationToken cancellationToken);

    /// <summary>Ostatnie sprawdzenie z odpowiedzią aktualną na swój dzień.</summary>
    Task<WeryfikacjaKontrahenta?> OstatniaRozstrzygnietaAsync(KontrahentId kontrahentId, RodzajWeryfikacji rodzaj, CancellationToken cancellationToken);

    /// <summary>Numery VAT UE z podanych, których VIES nie potwierdził w ostatnim rozstrzygniętym sprawdzeniu.</summary>
    Task<IReadOnlyList<string>> NiepotwierdzoneViesAsync(IReadOnlyCollection<string> numery, CancellationToken cancellationToken);

    Task<bool> MaRachunekSpozaWykazuAsync(KontrahentId kontrahentId, CancellationToken cancellationToken);

    /// <summary>Rachunki polskie aktywnych kontrahentów z NIP, niesprawdzone danego dnia: jeszcze bez wyniku albo kontrahenta, któremu firma jest winna pieniądze.</summary>
    Task<IReadOnlyList<(KontrahentId Kontrahent, RachunekKontrahentaId Rachunek)>> DoSprawdzeniaAsync(DateOnly dzien, int limit, CancellationToken cancellationToken);
}
