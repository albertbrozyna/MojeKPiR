namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Role własne, członkostwa (informacyjnie) i tabele infrastruktury tenanta z jawnie opisanym powodem wyłączenia.</summary>
internal sealed class TenancyBackup : IBackupContributor
{
    public string Module => "tenancy";

    public int ContractVersion => 1;

    public int Order => 10;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        // Role systemowe tworzy nowa firma z szablonów; odtwarzane są wyłącznie role własne.
        new("role")
        {
            EmptyCheckWhere = "kod_szablonu IS NULL",
            ImportFilter = row => row["kod_szablonu"] is null,
        },
        new("czlonkostwa") { Mode = BackupTableMode.ExportOnly },
        new("zaproszenia") { Mode = BackupTableMode.Excluded, Reason = "Tokeny zaproszeń (hash) i adresy zaproszonych osób nie przechodzą do innej firmy; zaproszenia wystawia się ponownie." },
        new("klucze_api") { Mode = BackupTableMode.Excluded, Reason = "Klucze API są sekretami (zapisany tylko hash); po przywróceniu wystawia się nowe." },
        new("idempotency_records") { Mode = BackupTableMode.Excluded, Reason = "Stan techniczny idempotencji żądań, bez wartości biznesowej." },
        new("outbox_messages") { Mode = BackupTableMode.Excluded, Reason = "Kolejka zdarzeń systemowych (tabela systemowa); zdarzenia nie są częścią danych firmy." },
        new("encryption_keys") { Mode = BackupTableMode.Excluded, Reason = "Klucze szyfrujące tenanta; archiwum zawiera dane jawne (szyfrowane w całości), a firma docelowa dostaje własny DEK." },
    ];
}

/// <summary>Łańcuch audytu jest archiwizowany osobnym torem (dowód pochodzenia danych, weryfikacja hashy) — nie przez tabele modułów.</summary>
internal sealed class AuditBackup : IBackupContributor
{
    public string Module => "audyt";

    public int ContractVersion => 1;

    public int Order => 5;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("audit_entries") { Mode = BackupTableMode.Excluded, Reason = "Archiwizowane osobnym torem: audit/audit_entries.ndjson z weryfikacją łańcucha; po restore trafia do tabeli dowodowej, a firma zaczyna nowy łańcuch." },
        new("audit_chain_heads") { Mode = BackupTableMode.Excluded, Reason = "Głowa łańcucha jest zapisana w manifeście (ostatni seq i hash); nowa firma ma własny łańcuch." },
        new("audyt_archiwalny") { PrimaryKey = "id", OptionalForeignKeys = ["operacja_id"] },
    ];
}

/// <summary>Tabele samego mechanizmu kopii zapasowych i RODO.</summary>
internal sealed class BackupRodoBackup : IBackupContributor
{
    public string Module => "backup_rodo";

    public int ContractVersion => 1;

    public int Order => 6;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("backupy") { Mode = BackupTableMode.Excluded, Reason = "Rejestr kopii tej firmy (metadane operacji); kopia nie zawiera własnych poprzedników." },
        new("restore_operacje") { Mode = BackupTableMode.Excluded, Reason = "Rejestr operacji przywracania tej firmy (metadane operacji)." },
        new("tenant_usuniecia") { Mode = BackupTableMode.Excluded, Reason = "Zlecenie usunięcia dotyczy konkretnej firmy i nie przechodzi do nowej." },
        new("rodo_anonimizacje") { OptionalForeignKeys = ["podmiot_id"], UserColumns = ["wykonal"] },
    ];
}
