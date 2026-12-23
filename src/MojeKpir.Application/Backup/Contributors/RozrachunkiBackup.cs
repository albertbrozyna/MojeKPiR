namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Rozrachunki i płatności (etap 11a) razem z korektami kwot i przypisaniami.</summary>
internal sealed class RozrachunkiBackup : IBackupContributor
{
    public string Module => "rozrachunki";

    public int ContractVersion => 1;

    public int Order => 49;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("rozrachunki") { OptionalForeignKeys = ["dokument_id", "kontrahent_id"], OrderBy = "utworzono_o, id" },
        new("rozrachunki_zmiany") { PrimaryKey = null, ForeignKeys = ["rozrachunek_id"], OptionalForeignKeys = ["dokument_id"], OrderBy = "rozrachunek_id, dokument_id" },
        new("platnosci") { OptionalForeignKeys = ["kontrahent_id"], OrderBy = "data, id" },
        new("platnosci_alokacje") { PrimaryKey = null, ForeignKeys = ["platnosc_id", "rozrachunek_id"], OrderBy = "platnosc_id, rozrachunek_id" },
    ];
}
