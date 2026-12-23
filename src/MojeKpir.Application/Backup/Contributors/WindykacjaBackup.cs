namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Noty odsetkowe, wezwania i ich wysyłki (etap 11a).</summary>
internal sealed class WindykacjaBackup : IBackupContributor
{
    public string Module => "windykacja";

    public int ContractVersion => 1;

    public int Order => 50;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("pisma_windykacyjne") { OptionalForeignKeys = ["kontrahent_id"], OrderBy = "utworzono_o, id" },
        new("pisma_windykacyjne_wysylki") { ForeignKeys = ["pismo_id"], OrderBy = "zlecono_o, id" },
    ];
}
