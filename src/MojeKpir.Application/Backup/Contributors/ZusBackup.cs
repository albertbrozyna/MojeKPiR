namespace MojeKpir.Application.Backup.Contributors;

/// <summary>ZUS (etap 09a): ustawienia, zatwierdzone wersje składek i wpłaty.</summary>
internal sealed class ZusBackup : IBackupContributor
{
    public string Module => "zus";

    public int ContractVersion => 1;

    public int Order => 49;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("zus_ustawienia") { OrderBy = "obowiazuje_od" },
        new("zus_skladki") { OrderBy = "miesiac, wersja" },
        new("zus_platnosci") { OrderBy = "data, id" },
    ];
}
