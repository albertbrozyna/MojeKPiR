using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Application.Zalaczniki;

/// <summary>
/// Klucz obiektu w magazynie plików: tenant + nazwa (SHA-256 treści jawnej, 64 znaki hex). Nazwa nigdy nie pochodzi od użytkownika,
/// a konstruktor odrzuca wszystko poza <c>[0-9a-f]{64}</c> — ścieżki w magazynie są budowane wyłącznie z tego klucza (ochrona przed path traversal).
/// </summary>
public readonly record struct StorageKey
{
    public StorageKey(TenantId tenant, string name)
    {
        if (!Poprawna(name))
        {
            throw new ArgumentException("Nazwa obiektu musi być 64 znakami szesnastkowymi (małe litery).", nameof(name));
        }

        Tenant = tenant;
        Name = name;
    }

    public TenantId Tenant { get; }

    public string Name { get; }

    public static bool Poprawna(string? name) =>
        name is { Length: 64 } && name.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    public override string ToString() => $"{Tenant.Value:N}/{Name}";
}

/// <summary>Magazyn plików (strumieniowo). Adapter lokalny: <c>FileSystemStorage</c>; kolejne (S3/MinIO) to nowe klasy — bez zmian w rdzeniu.</summary>
public interface IFileStorage
{
    /// <summary>Zapisuje treść pod kluczem (idempotentnie: istniejący obiekt o tym samym kluczu nie jest nadpisywany). Zapis atomowy.</summary>
    Task PutAsync(StorageKey key, Stream content, CancellationToken cancellationToken);

    /// <summary>Otwiera obiekt do odczytu; <c>null</c>, gdy nie istnieje.</summary>
    Task<Stream?> OpenReadAsync(StorageKey key, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(StorageKey key, CancellationToken cancellationToken);

    Task DeleteAsync(StorageKey key, CancellationToken cancellationToken);

    /// <summary>Firmy, które mają w magazynie jakiekolwiek pliki.</summary>
    Task<IReadOnlyList<TenantId>> ListTenantsAsync(CancellationToken cancellationToken);

    /// <summary>Obiekty firmy; pliki o nazwach spoza schematu <see cref="StorageKey"/> są pomijane.</summary>
    IAsyncEnumerable<ObiektMagazynu> ListAsync(TenantId tenant, CancellationToken cancellationToken);

    /// <summary>Niedokończone zapisy starsze niż <paramref name="starszeNiz"/>; zwraca ich liczbę, a przy <paramref name="usun"/> je kasuje.</summary>
    Task<int> CleanTemporaryAsync(DateTimeOffset starszeNiz, bool usun, CancellationToken cancellationToken);
}

public sealed record ObiektMagazynu(StorageKey Klucz, long Rozmiar, DateTimeOffset Zapisano);

/// <summary>Szyfrowanie treści plików kluczem pojedynczego pliku (AES-256-GCM w porcjach); klucz pliku jest owijany DEK tenanta przez <c>IFieldEncryptor</c>.</summary>
public interface IFileCipher
{
    byte[] NewFileKey();

    /// <summary>Strumień szyfrogramu (do odczytu) z jawnego strumienia źródłowego.</summary>
    Stream Encrypt(Stream plain, byte[] fileKey);

    /// <summary>Strumień jawnej treści z szyfrogramu; zmanipulowana treść → <c>CryptographicException</c> przy odczycie porcji.</summary>
    Stream Decrypt(Stream cipher, byte[] fileKey);
}

/// <summary>Wykrywanie typu treści po sygnaturze (magic bytes); deklarowany <c>Content-Type</c> i rozszerzenie są ignorowane.</summary>
public interface IContentTypeDetector
{
    /// <summary>Wykryty typ MIME albo <c>null</c>, gdy treść nie pasuje do żadnego znanego formatu.</summary>
    string? Detect(ReadOnlySpan<byte> head);
}

public enum WynikSkanu
{
    Czysty = 1,
    Zainfekowany = 2,
    Nieprzeskanowany = 0,
}

/// <summary>Skaner antywirusowy jako port; domyślnie <c>NoOpVirusScanner</c> (status „nieprzeskanowany”), opcjonalnie ClamAV (konfiguracja <c>Zalaczniki:Skaner</c>).</summary>
public interface IVirusScanner
{
    /// <summary>Skanuje treść od bieżącej pozycji strumienia (po skanie wywołujący przewija strumień). Niedostępność skanera: wyjątek.</summary>
    Task<WynikSkanu> ScanAsync(Stream content, CancellationToken cancellationToken);
}

public interface IZalacznikRepository
{
    void Add(Zalacznik zalacznik);

    /// <summary>Rejestruje nową wersję dodaną do istniejącego (śledzonego) załącznika jako nowy wiersz.</summary>
    void Attach(WersjaZalacznika wersja);

    /// <summary>Zapis zmiany tagów: nowe wiersze jako dodane, usunięte jako skasowane (tagi są jedyną daną załącznika, którą wolno kasować fizycznie).</summary>
    void ZapiszZmianeTagow(ZmianaTagow zmiana);

    /// <summary>Wszystkie wersje tenanta o danej sumie SHA-256 (ta sama treść bywa współdzielona przez kilka załączników — wynik skanu dotyczy wszystkich).</summary>
    Task<IReadOnlyList<WersjaZalacznika>> ListVersionsBySha256Async(string sha256, CancellationToken cancellationToken);

    /// <summary>Strona niepustych, nieusuniętych załączników z końcem retencji przed <paramref name="dzis"/> (kandydaci do usunięcia; bez wersji), od najstarszej retencji.</summary>
    Task<IReadOnlyList<Zalacznik>> KandydaciDoUsunieciaAsync(IReadOnlyCollection<string> typyWlascicieli, DateOnly dzis, int pominiecie, int limit, CancellationToken cancellationToken);

    Task<int> PoliczKandydatowAsync(DateOnly dzis, CancellationToken cancellationToken);

    /// <summary>Załącznik z wersjami; <c>null</c> także dla zasobu obcego tenanta (filtr EF + RLS).</summary>
    Task<Zalacznik?> GetAsync(ZalacznikId id, CancellationToken cancellationToken);

    /// <summary>Którzy ze wskazanych właścicieli mają choć jeden nieusunięty załącznik.</summary>
    Task<IReadOnlySet<Guid>> WlascicieleZPlikamiAsync(string typ, IReadOnlyCollection<Guid> wlasciciele, CancellationToken cancellationToken);

    /// <summary>Strona wyników (limit + 1 wierszy, by wykryć kolejną stronę), bez wersji.</summary>
    Task<IReadOnlyList<Zalacznik>> SearchAsync(KryteriaZalacznikow kryteria, CancellationToken cancellationToken);

    /// <summary>Blokada (do końca transakcji) zapisu treści o danej sumie SHA-256 w tenancie — serializuje równoległe uploady tej samej treści.</summary>
    Task LockContentAsync(string sha256, CancellationToken cancellationToken);

    /// <summary>Dowolna wersja tenanta o danej sumie SHA-256 (deduplikacja treści: ten sam obiekt i klucz pliku).</summary>
    Task<WersjaZalacznika?> FindVersionBySha256Async(string sha256, CancellationToken cancellationToken);
}

/// <summary><c>TypyWlascicieli</c> — typy, które bieżący użytkownik może przeglądać (puste = brak wyników).</summary>
public sealed record KryteriaZalacznikow(
    IReadOnlyCollection<string> TypyWlascicieli, Guid? WlascicielId, string? Fraza, string? TypTresci, bool Usuniete, int Pominiecie, int Limit, string? Tag = null,
    bool Kwarantanna = false);

/// <summary>Typ encji, do której można przypiąć załączniki. Nowy typ = nowa klasa (także w pluginie), bez edycji rdzenia.</summary>
public interface IWlascicielZalacznika
{
    /// <summary>Stabilny kod typu (np. <c>kontrahent</c>) — wartość <c>WlascicielTyp</c>.</summary>
    string Typ { get; }

    string Nazwa { get; }

    /// <summary>Uprawnienie wymagane (oprócz <c>zalaczniki.odczyt</c>) do przeglądania załączników właściciela.</summary>
    string UprawnienieOdczytu { get; }

    /// <summary>Uprawnienie wymagane (oprócz <c>zalaczniki.dodaj</c>/<c>usun</c>) do zmian załączników właściciela.</summary>
    string UprawnienieZapisu { get; }

    /// <summary>Dozwolone typy treści (MIME) dla tego właściciela; część wspólna z listą z konfiguracji.</summary>
    IReadOnlySet<string> DozwoloneTypyTresci { get; }

    /// <summary>Czy właściciel istnieje w bieżącym tenancie (filtr EF + RLS).</summary>
    Task<bool> IstniejeAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Opis właściciela do wyszukiwania (np. nazwa kontrahenta, numer dokumentu); domyślnie brak.</summary>
    Task<string?> EtykietaAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    /// <summary>Adres ekranu właściciela w SPA (link z karty załącznika); domyślnie brak linku.</summary>
    string? SciezkaUi(Guid id) => null;

    /// <summary>
    /// Daty dokumentów (koniec okresu/data wystawienia), z którymi właściciel jest powiązany — podstawa retencji (<see cref="PolitykaRetencji"/>).
    /// Domyślnie brak (załącznik niepowiązany z dokumentem księgowym).
    /// </summary>
    Task<IReadOnlyList<DateOnly>> DatyDokumentowAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DateOnly>>([]);
}

/// <summary>Rejestr typów właścicieli (zbudowany z wszystkich <see cref="IWlascicielZalacznika"/>; kody unikalne).</summary>
public sealed class WlascicieleZalacznikow
{
    private readonly Dictionary<string, IWlascicielZalacznika> _byType;

    public WlascicieleZalacznikow(IEnumerable<IWlascicielZalacznika> owners)
    {
        ArgumentNullException.ThrowIfNull(owners);
        _byType = [];
        foreach (var owner in owners)
        {
            if (!_byType.TryAdd(owner.Typ, owner))
            {
                throw new InvalidOperationException($"Typ właściciela załączników '{owner.Typ}' jest zarejestrowany więcej niż raz.");
            }
        }
    }

    public IReadOnlyCollection<IWlascicielZalacznika> All => _byType.Values;

    public IWlascicielZalacznika? Find(string? typ) => typ is not null && _byType.TryGetValue(typ.Trim().ToLowerInvariant(), out var owner) ? owner : null;
}

/// <summary>Ustawienia załączników (sekcja <c>Zalaczniki</c>).</summary>
public sealed class ZalacznikiOptions
{
    public const string Section = "Zalaczniki";

    /// <summary>Maksymalny rozmiar pliku w bajtach (domyślnie 10 MiB).</summary>
    public long MaksRozmiarBajtow { get; set; } = 10L * 1024 * 1024;

    /// <summary>Globalna lista dozwolonych typów MIME (po sygnaturze); właściciel może ją tylko zawęzić.</summary>
    public IList<string> DozwoloneTypy { get; set; } = ["application/pdf", "image/jpeg", "image/png", "text/plain"];

    /// <summary>Magazyn: <c>Katalog</c> to korzeń lokalnego magazynu plików (poza katalogiem aplikacji; wolumen trwały).</summary>
    public string Katalog { get; set; } = "data/zalaczniki";

    /// <summary>Skaner: <c>none</c> (domyślnie) lub <c>clamav</c>.</summary>
    public SkanerOptions Skaner { get; set; } = new();

    public SprzatanieOptions Sprzatanie { get; set; } = new();

    public RetencjaOptions Retencja { get; set; } = new();

    /// <summary>Maksymalna liczba wyników wyszukiwania pełnotekstowego (limit kosztu zapytania); dalsze strony tnie ten sam limit.</summary>
    public int MaksWynikowWyszukiwania { get; set; } = 1000;
}

/// <summary>Retencja załączników (<c>Zalaczniki:Retencja</c>). Okres z przepisów nie jest zgadywany — brak <see cref="Lata"/> = brak automatycznej retencji (V-16).</summary>
public sealed class RetencjaOptions
{
    /// <summary>Liczba lat (liczona od końca roku dokumentu) — wartość do ustalenia z doradcą podatkowym (docs/BACKLOG.md, O-13a-9); <c>null</c> = nieustawiona.</summary>
    public int? Lata { get; set; }

    public string Cron { get; set; } = "0 17 4 * * ?";
}

/// <summary>Sprzątanie osieroconych plików (<c>Zalaczniki:Sprzatanie</c>).</summary>
public sealed class SprzatanieOptions
{
    public string Cron { get; set; } = "0 41 3 * * ?";

    /// <summary><c>false</c> (domyślnie): tylko raport w logu. <c>true</c>: kasowanie — świadoma decyzja operatora.</summary>
    public bool Kasuj { get; set; }

    /// <summary>Pliki młodsze niż tyle dni nie są ruszane (minimum 1). Wartość techniczna, nie okres przechowywania z przepisów.</summary>
    public int KarencjaDni { get; set; } = 30;

    /// <summary>Gdy firma ma więcej osieroconych plików, nic nie jest kasowane — zwykle znaczy to bazę odtworzoną ze starszej kopii niż magazyn.</summary>
    public int BezpiecznikNaFirme { get; set; } = 100;
}

public sealed class SkanerOptions
{
    public string Typ { get; set; } = "none";

    public string Host { get; set; } = "localhost";

    public int Port { get; set; } = 3310;

    public int TimeoutSekundy { get; set; } = 30;

    /// <summary>Gdy skaner jest skonfigurowany, ale niedostępny: <c>true</c> = upload odrzucony (domyślnie), <c>false</c> = zapis ze statusem „nieprzeskanowany”.</summary>
    public bool OdrzucajGdyNiedostepny { get; set; } = true;
}
