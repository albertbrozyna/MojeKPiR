namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Ewidencja przychodów (z Lp i licznikami), jej miesiące i zatwierdzony ryczałt.</summary>
internal sealed class RyczaltBackup : IBackupContributor
{
    public string Module => "ryczalt";

    public int ContractVersion => 1;

    public int Order => 51;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("ryczalt_wpisy") { ForeignKeys = ["powiazany_wpis_id"], OptionalForeignKeys = ["dokument_zrodlowy_id"], OrderBy = "rok, id" },
        new("ryczalt_okresy_ewidencji") { OrderBy = "rok, miesiac" },
        new("ryczalt_lp_liczniki") { PrimaryKey = null, OrderBy = "rok" },
        new("ryczalt_zatwierdzone") { OrderBy = "okres, wersja" },
    ];
}
