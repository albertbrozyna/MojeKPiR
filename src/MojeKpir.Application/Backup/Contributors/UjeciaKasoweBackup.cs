namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Przychody i koszty ujęte w dniu zapłaty (etap 11k) — po rozrachunkach i płatnościach.</summary>
internal sealed class UjeciaKasoweBackup : IBackupContributor
{
    public string Module => "kpir_ujecia_kasowe";

    public int ContractVersion => 1;

    public int Order => 50;

    public IReadOnlyList<BackupTable> Tables { get; } =
        [new("kpir_ujecia_kasowe") { ForeignKeys = ["platnosc_id", "rozrachunek_id"], OptionalForeignKeys = ["dokument_id", "cofa_id"], OrderBy = "utworzono_o, id" }];
}
