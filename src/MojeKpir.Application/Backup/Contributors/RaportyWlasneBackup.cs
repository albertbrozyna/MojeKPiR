namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Raporty użytkownika (ADR-102): odtwarzane tylko firmowe (osobiste dotyczą kont spoza archiwum); autor wersji = użytkownik odtwarzający.</summary>
internal sealed class RaportyWlasneBackup : IBackupContributor
{
    public string Module => "raporty_wlasne";

    public int ContractVersion => 1;

    public int Order => 28;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("raporty_wlasne") { ImportFilter = row => row["uzytkownik_id"] is null },
        new("raporty_wlasne_wersje") { ForeignKeys = ["raport_id"], UserColumns = ["autor"], ImportFilter = row => row["uzytkownik_id"] is null },
    ];
}
