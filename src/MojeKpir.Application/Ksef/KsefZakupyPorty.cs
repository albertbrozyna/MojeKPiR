using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>
/// Konfiguracja <c>Ksef:Pobieranie</c>. Wartości domyślne mieszczą się w limitach KSeF 2.0 na podmiot (<c>limity-api.md</c>, odczyt 2026-12-24, V-06): 20 zapytań o listę
/// i 64 pobrania pliku na godzinę — 5 stron i 15 plików co 15 minut.
/// </summary>
public sealed class PobieranieKsefOptions
{
    /// <summary>API przyjmuje 10–250.</summary>
    public int RozmiarStrony { get; set; } = 250;

    public int MaksStron { get; set; } = 5;

    /// <summary>Strony listy sprzedaży (ADR-101) na przebieg. Gdy firma pobiera obie listy, zakupom zostaje reszta z <see cref="MaksStron"/> — limit KSeF jest wspólny.</summary>
    public int MaksStronSprzedazy { get; set; } = 2;

    public int MaksPlikow { get; set; } = 15;

    /// <summary>Zakres dat jednego zapytania; API dopuszcza najwyżej 100 dni.</summary>
    public int OknoDni { get; set; } = 90;

    /// <summary>Jak daleko wstecz firma może zacząć pobieranie.</summary>
    public int MaksWsteczDni { get; set; } = 730;

    /// <summary>Po jakim czasie dokończyć przebieg, który nie zmieścił się w limitach.</summary>
    public TimeSpan Kontynuacja { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Najmniejszy odstęp między przebiegami zlecanymi ręcznie.</summary>
    public TimeSpan OdstepReczny { get; set; } = TimeSpan.FromMinutes(3);

    public int MaksProb { get; set; } = 8;
}

/// <summary>Które żądania do KSeF wolno wysłać przy danej konfiguracji (środowisko sprawdza brama osobno).</summary>
public static class ZaporaKsef
{
    /// <summary>Wysyłka i pobieranie mają osobne wyłączniki; logowanie i klucze publiczne są wspólne. Nieznana ścieżka jest zabroniona.</summary>
    public static bool Dozwolone(KsefOptions o, string sciezka) => sciezka.Split('/', '?')[0] switch
    {
        "sessions" => o.WysylkaWlaczona,
        "invoices" => o.PobieranieWlaczone,
        "auth" or "security" => o.WysylkaWlaczona || o.PobieranieWlaczone,
        _ => false,
    };
}

/// <summary>Okno zapytania o listę; <paramref name="Do"/> = <c>null</c> — do chwili obecnej; <paramref name="Zakres"/> — firma jako nabywca albo sprzedawca.</summary>
public sealed record ZapytanieZakupowKsef(DateTimeOffset Od, DateTimeOffset? Do, int Strona, int Rozmiar, ZakresImportuKsef Zakres = ZakresImportuKsef.Zakup);

/// <summary>
/// Strona listy faktur, rosnąco wg chwili trwałego zapisu. <paramref name="Ucieta"/> — KSeF osiągnął limit wyników i dalszą część trzeba pobrać od daty ostatniej faktury.
/// <paramref name="Hwm"/> — do tej chwili lista jest kompletna i już się nie zmieni.
/// </summary>
public sealed record StronaZakupowKsef(IReadOnlyList<MetadaneFakturyKsef> Faktury, bool Wiecej, bool Ucieta, DateTimeOffset? Hwm);

/// <summary>Odczyt faktur, w których firma jest nabywcą, i listy faktur, w których jest sprzedawcą. Te same zasady co <see cref="IKsefGateway"/>: bez wyjątków sieci i bez ujawniania tokenów.</summary>
public interface IKsefZakupyGateway
{
    Task<WynikKsef<StronaZakupowKsef>> ListaZakupowAsync(PolaczenieKsef polaczenie, ZapytanieZakupowKsef zapytanie, CancellationToken cancellationToken);

    /// <summary>Plik XML faktury; skrót sprawdza wywołujący.</summary>
    Task<WynikKsef<byte[]>> PobierzFaktureAsync(PolaczenieKsef polaczenie, string numerKsef, CancellationToken cancellationToken);
}

public sealed record KryteriaZakupowKsef(
    StatusFakturyZakupuKsef? Status, SrodowiskoKsef? Srodowisko, string? Fraza, DateTimeOffset? Od, DateTimeOffset? PrzedDniem, int Pominiecie, int Limit);

public interface IKsefZakupyRepository
{
    void Add(ImportKsef import);

    void Add(FakturaZakupuKsef faktura);

    void Add(PlikFakturyZakupuKsef plik);

    /// <summary>Stan pobierania zakupów.</summary>
    Task<ImportKsef?> ImportAsync(SrodowiskoKsef srodowisko, CancellationToken cancellationToken);

    Task<ImportKsef?> ImportAsync(SrodowiskoKsef srodowisko, ZakresImportuKsef zakres, CancellationToken cancellationToken);

    Task<FakturaZakupuKsef?> FakturaAsync(FakturaZakupuKsefId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<FakturaZakupuKsef>> PoDokumencieAsync(Guid dokumentId, CancellationToken cancellationToken);

    /// <summary>Które z podanych numerów KSeF firma już ma.</summary>
    Task<IReadOnlySet<string>> ZnaneNumeryAsync(SrodowiskoKsef srodowisko, IReadOnlyCollection<string> numery, CancellationToken cancellationToken);

    /// <summary>Od najnowszej; o jeden wiersz więcej niż limit, gdy są następne.</summary>
    Task<IReadOnlyList<FakturaZakupuKsef>> SzukajAsync(KryteriaZakupowKsef kryteria, CancellationToken cancellationToken);

    Task<int> LiczbaAsync(SrodowiskoKsef srodowisko, StatusFakturyZakupuKsef status, CancellationToken cancellationToken);

    /// <summary>Faktury, których plik trzeba teraz pobrać.</summary>
    Task<IReadOnlyList<FakturaZakupuKsef>> DoPobraniaAsync(SrodowiskoKsef srodowisko, DateTimeOffset teraz, int limit, CancellationToken cancellationToken);

    /// <summary>Najbliższa chwila, w której czeka jakiś plik; <c>null</c> — wszystkie pobrane.</summary>
    Task<DateTimeOffset?> NajblizszyPlikAsync(SrodowiskoKsef srodowisko, CancellationToken cancellationToken);

    Task<byte[]?> TrescAsync(FakturaZakupuKsefId id, CancellationToken cancellationToken);

    /// <summary>
    /// Nieanulowany dokument zakupu tej faktury wprowadzony wcześniej: ten sam numer KSeF albo NIP dostawcy, numer i rok — o ile nie ma już innego numeru KSeF.
    /// </summary>
    Task<DokumentZakupu?> WprowadzonyAsync(FakturaZakupuKsef faktura, CancellationToken cancellationToken);

    /// <summary>Nieanulowany dokument zakupu wskazany przez użytkownika.</summary>
    Task<DokumentZakupu?> DokumentAsync(Guid dokumentId, CancellationToken cancellationToken);
}

internal static class KsefZakupySupport
{
    public const string TypFaktury = "ksef-zakup";
    public const string TypImportu = "ksef-zakupy-import";

    public static readonly Error NieIstnieje = Error.NotFound("ksef.zakup_nie_istnieje", "Faktura z KSeF nie istnieje.");
    public static readonly Error Wylaczone = Error.BusinessRule("ksef.pobieranie_wylaczone", "Pobieranie faktur z KSeF jest wyłączone w konfiguracji programu.");

    /// <summary>Połączenie, przez które wolno teraz pobierać. Przełącznik niezależny od wysyłki, zapora środowisk wspólna.</summary>
    public static Result<PolaczenieKsef> Gotowe(PolaczenieKsef? p, KsefOptions o) =>
        !o.PobieranieWlaczone ? Wylaczone : p is null ? KsefWysylkaSupport.BrakPolaczenia : !o.Dla(p.Srodowisko).Dozwolone ? KsefWysylkaSupport.SrodowiskoNiedozwolone : p;
}
