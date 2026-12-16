namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Spisy z natury księgi (pozycje w jsonb); odwołanie do zapisu księgi (<c>wpis_kpir_id</c>) odtwarzane po zapisach — moduł <c>kpir</c> ma niższy porządek.</summary>
internal sealed class SpisyKpirBackup : IBackupContributor
{
    public string Module => "kpir_spisy";

    public int ContractVersion => 1;

    public int Order => 46;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("kpir_spisy") { ForeignKeys = ["wpis_kpir_id"], OrderBy = "rok, data_spisu, id" },
    ];
}
