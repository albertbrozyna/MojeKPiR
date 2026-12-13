namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Układy interfejsu (ADR-062): odtwarzane tylko układy firmy (osobiste dotyczą kont spoza archiwum); autor wersji = użytkownik odtwarzający.</summary>
internal sealed class UkladyUiBackup : IBackupContributor
{
    public string Module => "uklady_ui";

    public int ContractVersion => 1;

    public int Order => 27;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("uklady_ui") { ImportFilter = row => row["uzytkownik_id"] is null },
        new("uklady_ui_wersje") { ForeignKeys = ["uklad_id"], UserColumns = ["autor"], ImportFilter = row => row["uzytkownik_id"] is null },
    ];
}
