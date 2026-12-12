using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Backup;

/// <summary>Ustawienia kopii zapasowych tenanta (sekcja <c>Backup</c>). Wszystkie progi można zmienić konfiguracją.</summary>
public sealed class BackupOptions
{
    public const string Section = "Backup";

    /// <summary>Korzeń lokalnego magazynu archiwów (adapter domyślny portu <see cref="IBackupSink"/>); wolumen trwały, poza katalogiem aplikacji.</summary>
    public string Katalog { get; set; } = "data/backup";

    /// <summary>Iteracje PBKDF2-HMAC-SHA512 przy wyprowadzaniu klucza archiwum z hasła (jak hasła kont, ADR-014; wartość do potwierdzenia — V-22).</summary>
    public int KdfIteracje { get; set; } = 210_000;

    /// <summary>Maksymalny rozmiar zaszyfrowanego archiwum (bajty): limit uploadu przy restore i rozmiaru eksportu.</summary>
    public long MaksRozmiarBajtow { get; set; } = 512L * 1024 * 1024;

    /// <summary>Maksymalny łączny rozmiar po rozpakowaniu (ochrona przed zip bomb).</summary>
    public long MaksRozmiarPoRozpakowaniuBajtow { get; set; } = 1024L * 1024 * 1024;

    /// <summary>Maksymalna liczba wpisów w archiwum.</summary>
    public int MaksWpisowWArchiwum { get; set; } = 100_000;

    /// <summary>Maksymalna liczba aktywnych (oczekujących, w toku, gotowych) kopii jednego tenanta.</summary>
    public int MaksAktywnychKopii { get; set; } = 5;

    /// <summary>Po tylu godzinach gotowa kopia wygasa (plik jest usuwany z magazynu).</summary>
    public int WaznoscGodzin { get; set; } = 24;

    /// <summary>Pobranie pliku kopii jest jednorazowe (kolejne żądanie → 409); kopię można utworzyć ponownie.</summary>
    public bool JednorazowePobranie { get; set; } = true;

    /// <summary>Usuwanie firmy (Q-09): tryb i okres retencji; wartość retencji nie jest zgadywana — wymaga jawnej konfiguracji.</summary>
    public UsuwanieFirmyOptions Usuwanie { get; set; } = new();

    /// <summary>Wyrażenie cron joba przetwarzającego kolejkę kopii i restore (Quartz).</summary>
    public string KolejkaCron { get; set; } = "0/20 * * * * ?";

    /// <summary>Wyrażenie cron joba retencji (wygaszanie kopii, usuwanie firm).</summary>
    public string RetencjaCron { get; set; } = "0 15 3 * * ?";
}

public static class TrybUsuwaniaFirmy
{
    /// <summary>Fizyczne usunięcie dopiero po upływie okresu retencji (domyślnie; wymaga ustawienia <c>RetencjaLat</c>).</summary>
    public const string PoOkresieRetencji = "PoOkresieRetencji";

    /// <summary>Fizyczne usunięcie po pobraniu kopii i jawnym potwierdzeniu przejęcia obowiązku przechowywania przez użytkownika.</summary>
    public const string PoPotwierdzeniuKopii = "PoPotwierdzeniuKopii";
}

public sealed class UsuwanieFirmyOptions
{
    public string Tryb { get; set; } = TrybUsuwaniaFirmy.PoOkresieRetencji;

    /// <summary>Okres retencji w latach liczony od dnia zlecenia usunięcia. <c>null</c> = nieustawiony → job nigdy nie usuwa (BACKLOG, V-16).</summary>
    public int? RetencjaLat { get; set; }
}

/// <summary>Ustawienia RODO (sekcja <c>Rodo</c>).</summary>
public sealed class RodoOptions
{
    public const string Section = "Rodo";

    /// <summary>Okres, po którym wolno anonimizować kontrahenta powiązanego z dokumentami (lata od ostatniej daty z <see cref="IPodstawaRetencji"/>). <c>null</c> = nieustawiony → odmowa (V-16).</summary>
    public int? RetencjaLat { get; set; }
}

/// <summary>Rodzaj tabeli w archiwum.</summary>
public enum BackupTableMode
{
    /// <summary>Eksportowana i odtwarzana (z mapowaniem ID).</summary>
    Restore = 0,

    /// <summary>Eksportowana (dowód, informacja), ale pomijana przy restore.</summary>
    ExportOnly = 1,

    /// <summary>Świadomie wyłączona z archiwum (powód obowiązkowy); test kompletności wymaga jawnej decyzji dla każdej tabeli z <c>tenant_id</c>.</summary>
    Excluded = 2,
}

/// <summary>
/// Opis tabeli tenanta w archiwum. Nazwy kolumn to nazwy fizyczne (snake_case). Tabela musi mieć kolumnę <c>tenant_id</c>
/// (wartość przy restore zawsze pochodzi z kontekstu, nigdy z pliku).
/// </summary>
public sealed record BackupTable(string Name)
{
    public BackupTableMode Mode { get; init; } = BackupTableMode.Restore;

    /// <summary>Powód wyłączenia (wymagany dla <see cref="BackupTableMode.Excluded"/>).</summary>
    public string? Reason { get; init; }

    /// <summary>Kolumna klucza głównego typu uuid, mapowana na nowe ID przy restore; <c>null</c> dla kluczy złożonych.</summary>
    public string? PrimaryKey { get; init; } = "id";

    /// <summary>Kolumny uuid (lub uuid[]) wskazujące wiersze innych tabel archiwum — przemapowywane; brak odwołanego wiersza = archiwum niespójne.</summary>
    public IReadOnlyList<string> ForeignKeys { get; init; } = [];

    /// <summary>Jak <see cref="ForeignKeys"/>, ale odwołanie spoza archiwum jest dopuszczalne (powiązanie polimorficzne) i zostaje bez zmian.</summary>
    public IReadOnlyList<string> OptionalForeignKeys { get; init; } = [];

    /// <summary>Kolumny uuid wskazujące konto użytkownika (autor, wykonawca): przy restore przypisywane użytkownikowi odtwarzającemu.</summary>
    public IReadOnlyList<string> UserColumns { get; init; } = [];

    /// <summary>Kolejność wierszy (deterministyczny eksport); domyślnie <c>id</c>.</summary>
    public string? OrderBy { get; init; }

    /// <summary>Filtr SQL (stała z kodu, nie od użytkownika) wierszy brane pod uwagę przy sprawdzaniu pustości tenanta docelowego.</summary>
    public string? EmptyCheckWhere { get; init; }

    /// <summary>Wiersz do pominięcia przy restore (np. rola systemowa, wiersz przypisany do konta spoza archiwum).</summary>
    public Func<DataObject, bool>? ImportFilter { get; init; }

    /// <summary>Transformacja wierszy (odszyfrowanie przy eksporcie, szyfrowanie nowym kluczem przy restore).</summary>
    public IBackupRowTransformer? Transformer { get; init; }
}

/// <summary>
/// Moduł dokładający swoje tabele do archiwum (nowy moduł = nowa klasa, bez edycji istniejących). Kontrakt <see cref="ContractVersion"/>
/// jest zapisywany w manifeście; restore odrzuca archiwum z niezgodną wersją kontraktu modułu.
/// </summary>
public interface IBackupContributor
{
    /// <summary>Stabilna nazwa modułu (katalog <c>data/{Module}/</c> w archiwum).</summary>
    string Module { get; }

    int ContractVersion { get; }

    /// <summary>Kolejność importu (rosnąco): tabele zależne po tabelach, do których się odwołują.</summary>
    int Order { get; }

    IReadOnlyList<BackupTable> Tables { get; }
}

/// <summary>Dostęp transformatora do plików archiwum (załączniki): eksport dodaje, restore odczytuje.</summary>
public interface IBackupFiles
{
    bool Contains(string name);

    Task AddAsync(string name, Stream content, CancellationToken cancellationToken);

    /// <summary>Treść pliku z archiwum (zweryfikowana wcześniej sumą z manifestu); <c>null</c>, gdy brak.</summary>
    Task<Stream?> OpenAsync(string name, CancellationToken cancellationToken);
}

/// <summary>
/// Kontekst transformacji wiersza. Eksport: <see cref="Tenant"/> = tenant źródłowy. Restore: <see cref="Tenant"/> = docelowy, <see cref="IdMap"/> = stare → nowe ID,
/// <see cref="State"/> = stan operacji współdzielony między wierszami, <see cref="Compensations"/> = akcje cofające efekty uboczne poza bazą (np. pliki) po nieudanym restore.
/// </summary>
public sealed class BackupTransformContext(
    TenantId tenant, TenantId sourceTenant, IReadOnlyDictionary<Guid, Guid> idMap, IBackupFiles files, Guid? restoringUser)
{
    public TenantId Tenant { get; } = tenant;

    public TenantId SourceTenant { get; } = sourceTenant;

    public IReadOnlyDictionary<Guid, Guid> IdMap { get; } = idMap;

    public IBackupFiles Files { get; } = files;

    public Guid? RestoringUser { get; } = restoringUser;

    public Dictionary<string, object> State { get; } = [];

    public List<Func<Task>> Compensations { get; } = [];
}

/// <summary>Transformacja wierszy tabeli. Eksport: odszyfrowanie w miejscu (archiwum jest szyfrowane w całości). Restore: ID są już przemapowane, wiersz szyfrowany kluczem tenanta docelowego.</summary>
public interface IBackupRowTransformer
{
    Task ExportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken);

    Task ImportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken);
}

/// <summary>Źródło daty odniesienia retencji dla podmiotu (kontrahent): moduły dokumentów dokładają implementacje; brak implementacji = brak powiązanych dokumentów.</summary>
public interface IPodstawaRetencji
{
    /// <summary>Data ostatniego dokumentu/zdarzenia, które wymaga zachowania danych podmiotu; <c>null</c>, gdy brak powiązań.</summary>
    Task<DateOnly?> OstatniaDataAsync(string typPodmiotu, Guid podmiotId, CancellationToken cancellationToken);
}

/// <summary>Dostęp do danych tenanta na poziomie tabel (JSON), w bieżącym kontekście tenanta i transakcji. Implementacja: Infrastructure.</summary>
public interface IBackupDatabase
{
    /// <summary>Rozpoczyna transakcję (snapshot RepeatableRead dla eksportu, ReadCommitted dla restore); wywołujący musi ją zatwierdzić lub wycofać.</summary>
    Task<IBackupTransaction> BeginAsync(bool snapshot, CancellationToken cancellationToken);

    /// <summary>Wiersze tabeli bieżącego tenanta jako JSON (bez kolumny <c>tenant_id</c>).</summary>
    IAsyncEnumerable<DataObject> ReadAsync(string table, string? orderBy, CancellationToken cancellationToken);

    /// <summary>Wstawia wiersz do tabeli; <c>tenant_id</c> jest ustawiany z kontekstu tenanta.</summary>
    Task InsertAsync(string table, DataObject row, CancellationToken cancellationToken);

    Task<long> CountAsync(string table, string? where, CancellationToken cancellationToken);

    /// <summary>Identyfikator ostatniej zastosowanej migracji schematu (informacja w manifeście).</summary>
    Task<string?> SchemaVersionAsync(CancellationToken cancellationToken);
}

public interface IBackupTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);

    Task RollbackAsync(CancellationToken cancellationToken);
}

/// <summary>Magazyn archiwów (port). Adapter domyślny: lokalny system plików; S3/MinIO = nowa klasa.</summary>
public interface IBackupSink
{
    /// <summary>Zapisuje obiekt (<c>rodzaj</c>: <c>backup</c> albo <c>restore</c>); zwraca lokalizator.</summary>
    Task<string> WriteAsync(TenantId tenant, string rodzaj, Guid id, Stream content, CancellationToken cancellationToken);

    Task<Stream?> OpenReadAsync(TenantId tenant, string rodzaj, Guid id, CancellationToken cancellationToken);

    Task DeleteAsync(TenantId tenant, string rodzaj, Guid id, CancellationToken cancellationToken);
}

/// <summary>Materiał klucza archiwum: klucz AES-256 oraz nagłówek zapisywany przed szyfrogramem.</summary>
public sealed record BackupKey(byte[] Key, byte[] Header);

/// <summary>Otwarte archiwum: jawna treść ZIP (w pamięci, ograniczona limitem) i klucz do weryfikacji podpisu manifestu.</summary>
public sealed record OtwarteArchiwum(Stream Zip, byte[] Key);

/// <summary>Szyfrowanie całego archiwum (AES-256-GCM strumieniowo) kluczem z KDF hasła albo kluczem wynikającym z DEK tenanta.</summary>
public interface IBackupCipher
{
    /// <summary>Nowy klucz archiwum: z hasła (PBKDF2) albo losowy owinięty DEK tenanta, gdy hasło <c>null</c>.</summary>
    Task<BackupKey> CreateKeyAsync(TenantId tenant, Guid backupId, string? password, CancellationToken cancellationToken);

    /// <summary>Strumień do odczytu: nagłówek + szyfrogram jawnej treści.</summary>
    Stream Encrypt(Stream plain, BackupKey key);

    /// <summary>Odszyfrowuje archiwum do pamięci (limit rozmiaru); zły klucz/hasło lub manipulacja → <see cref="BackupCryptoException"/>.</summary>
    Task<OtwarteArchiwum> OpenAsync(Stream archive, string? password, long maxPlainBytes, CancellationToken cancellationToken);
}

public sealed class BackupCryptoException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Weryfikacja łańcucha audytu z wierszy archiwum (hash każdego wpisu liczony od zera; zgodność z głową łańcucha).</summary>
public interface IAuditArchiveVerifier
{
    AuditArchiveVerification Verify(Guid tenantId, IEnumerable<DataObject> entriesOrderedBySeq);
}

public sealed record AuditArchiveVerification(bool Ok, long Entries, long HeadSeq, string HeadHash, long? BrokenSeq, string? Reason);
