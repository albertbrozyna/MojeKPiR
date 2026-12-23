namespace MojeKpir.Application.Backup.Contributors;

/// <summary>PIT (etap 09b): zatwierdzone zaliczki, wpłaty i odliczenia.</summary>
internal sealed class PitBackup : IBackupContributor
{
    public string Module => "pit";

    public int ContractVersion => 1;

    public int Order => 50;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("pit_zaliczki") { OrderBy = "okres, wersja" },
        new("pit_wplaty") { OrderBy = "data, id" },
        new("pit_odliczenia") { OrderBy = "rok, id" },
        new("pit_scenariusze"),
    ];
}
