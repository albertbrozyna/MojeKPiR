namespace MojeKpir.Application.Backup;

public static class StatusKopii
{
    public const string Oczekuje = "Oczekuje";
    public const string WToku = "WToku";
    public const string Gotowy = "Gotowy";
    public const string Blad = "Blad";
    public const string Wygasl = "Wygasl";
}

public static class TrybKlucza
{
    /// <summary>Klucz archiwum z hasła podanego przez użytkownika (KDF).</summary>
    public const string Haslo = "haslo";

    /// <summary>Losowy klucz archiwum owinięty DEK tenanta źródłowego (odczyt wymaga DEK tej instancji).</summary>
    public const string KluczTenanta = "klucz-tenanta";
}

/// <summary>Rekord kopii zapasowej (metadane; bez hasła i bez klucza).</summary>
public sealed record KopiaZapasowaDto(
    Guid Id, string Status, string TrybKlucza, DateTimeOffset UtworzonoO, Guid? UtworzonoPrzez, long? Rozmiar, string? Sha256, string? ManifestSha256,
    DateTimeOffset? WygasaO, DateTimeOffset? PobranoO, string? Blad, DateTimeOffset? ZakonczonoO, IReadOnlyDictionary<string, long>? Wiersze);

public sealed record NowaKopia(Guid Id, string TrybKlucza, string? HasloZaszyfrowane, Guid? UtworzonoPrzez, DateTimeOffset UtworzonoO);

public sealed record WynikKopii(
    long Rozmiar, string Sha256, string ManifestSha256, DateTimeOffset WygasaO, DateTimeOffset ZakonczonoO, IReadOnlyDictionary<string, long> Wiersze);

/// <summary>Zlecenie z kolejki wraz z (zaszyfrowanym) hasłem — widoczne wyłącznie dla procesora kolejki.</summary>
public sealed record ZlecenieKopii(Guid Id, string TrybKlucza, string? HasloZaszyfrowane, Guid? UtworzonoPrzez);

public sealed record OperacjaPrzywrocenia(
    Guid Id, string Status, DateTimeOffset UtworzonoO, Guid? UtworzonoPrzez, Guid? ZrodloTenantId, string? ManifestSha256, string? Blad,
    DateTimeOffset? ZakonczonoO, IReadOnlyDictionary<string, long>? Wiersze, bool? LancuchAudytuZweryfikowany, long? WpisowAudytu);

public sealed record NowyRestore(Guid Id, string? HasloZaszyfrowane, Guid? UtworzonoPrzez, DateTimeOffset UtworzonoO);

public sealed record ZlecenieRestore(Guid Id, string? HasloZaszyfrowane, Guid? UtworzonoPrzez);

public sealed record WynikRestore(
    Guid ZrodloTenantId, string ManifestSha256, DateTimeOffset ZakonczonoO, IReadOnlyDictionary<string, long> Wiersze, bool LancuchAudytuZweryfikowany, long WpisowAudytu);

/// <summary>Rejestr kopii i operacji restore bieżącego tenanta (RLS). Implementacja: Infrastructure.</summary>
public interface IBackupStore
{
    Task AddBackupAsync(NowaKopia kopia, CancellationToken cancellationToken);

    Task<KopiaZapasowaDto?> GetBackupAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<KopiaZapasowaDto>> ListBackupsAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Liczba kopii w stanie Oczekuje/WToku/Gotowy.</summary>
    Task<int> CountActiveBackupsAsync(CancellationToken cancellationToken);

    /// <summary>Atomowo przejmuje najstarsze zlecenie (<c>FOR UPDATE SKIP LOCKED</c>) i ustawia stan WToku.</summary>
    Task<ZlecenieKopii?> ClaimBackupAsync(CancellationToken cancellationToken);

    Task CompleteBackupAsync(Guid id, WynikKopii wynik, CancellationToken cancellationToken);

    Task FailBackupAsync(Guid id, string blad, CancellationToken cancellationToken);

    /// <summary>Oznacza pobranie; zwraca <c>false</c>, gdy kopia została już pobrana (przy włączonym trybie jednorazowym).</summary>
    Task<bool> MarkDownloadedAsync(Guid id, bool jednorazowo, DateTimeOffset teraz, CancellationToken cancellationToken);

    /// <summary>Gotowe kopie po terminie ważności → Wygasl; zwraca ich identyfikatory (plik do usunięcia).</summary>
    Task<IReadOnlyList<Guid>> ExpireBackupsAsync(DateTimeOffset teraz, CancellationToken cancellationToken);

    Task AddRestoreAsync(NowyRestore restore, CancellationToken cancellationToken);

    Task<OperacjaPrzywrocenia?> GetRestoreAsync(Guid id, CancellationToken cancellationToken);

    Task<ZlecenieRestore?> ClaimRestoreAsync(CancellationToken cancellationToken);

    Task CompleteRestoreAsync(Guid id, WynikRestore wynik, CancellationToken cancellationToken);

    Task FailRestoreAsync(Guid id, string blad, CancellationToken cancellationToken);

    /// <summary>Czy w tenancie jest nierozstrzygnięta (Oczekuje/WToku) operacja restore.</summary>
    Task<bool> AnyRestoreInProgressAsync(CancellationToken cancellationToken);

    /// <summary>Zapisuje wpisy archiwalnego łańcucha audytu (dowód pochodzenia danych) w bieżącej transakcji.</summary>
    Task ArchiveAuditAsync(Guid restoreId, Guid sourceTenantId, IReadOnlyList<DataObject> entries, CancellationToken cancellationToken);
}

/// <summary>Zlecenie usunięcia firmy (stan <c>DoUsuniecia</c> w rejestrze tenantów + wiersz zlecenia).</summary>
public sealed record ZlecenieUsunieciaFirmy(Guid TenantId, DateTimeOffset ZleconoO, Guid ZleconoPrzez, string Tryb, Guid? PotwierdzonaKopiaId, bool PotwierdzonoPrzejecieObowiazku);

/// <summary>Cykl życia tenanta: zlecenie usunięcia, anulowanie i fizyczne usunięcie (funkcja bazy z wyjątkiem dla triggerów append-only).</summary>
public interface ITenantLifecycleStore
{
    Task<ZlecenieUsunieciaFirmy?> GetAsync(Domain.SharedKernel.Primitives.TenantId tenant, CancellationToken cancellationToken);

    /// <summary>Zapisuje zlecenie i ustawia status tenanta <c>DoUsuniecia</c>.</summary>
    Task RequestDeletionAsync(ZlecenieUsunieciaFirmy zlecenie, CancellationToken cancellationToken);

    /// <summary>Usuwa zlecenie i przywraca status <c>Aktywny</c>.</summary>
    Task CancelDeletionAsync(Domain.SharedKernel.Primitives.TenantId tenant, CancellationToken cancellationToken);

    /// <summary>Identyfikatory tenantów w stanie <c>DoUsuniecia</c> (rejestr systemowy).</summary>
    Task<IReadOnlyList<Guid>> ListPendingDeletionAsync(CancellationToken cancellationToken);

    /// <summary>Fizycznie usuwa wszystkie dane tenanta (w tym DEK) i oznacza rejestr jako usunięty; zwraca liczbę usuniętych wierszy.</summary>
    Task<long> PurgeAsync(Domain.SharedKernel.Primitives.TenantId tenant, CancellationToken cancellationToken);

    /// <summary>Klucze obiektów plików (SHA-256) tenanta — do usunięcia z magazynu przed purge.</summary>
    Task<IReadOnlyList<string>> ListFileKeysAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListBackupIdsAsync(CancellationToken cancellationToken);
}
