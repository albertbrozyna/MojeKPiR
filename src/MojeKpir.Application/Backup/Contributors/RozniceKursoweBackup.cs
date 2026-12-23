namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Różnice kursowe od zapłat w walucie (etap 11a) — po rozrachunkach i płatnościach.</summary>
internal sealed class RozniceKursoweBackup : IBackupContributor
{
    public string Module => "roznice_kursowe";

    public int ContractVersion => 1;

    public int Order => 50;

    public IReadOnlyList<BackupTable> Tables { get; } =
        [new("roznice_kursowe") { ForeignKeys = ["platnosc_id", "rozrachunek_id"], OptionalForeignKeys = ["dokument_id", "cofa_id"], OrderBy = "utworzono_o, id" }];
}
