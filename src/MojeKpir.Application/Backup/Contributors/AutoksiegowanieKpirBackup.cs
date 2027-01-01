namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Rejestr auto-księgowania dokumentów do KPiR (etap 07a-2): wynik reguły per (dokument, reguła) — wpis, pominięcie albo odrzucenie do ponowienia.</summary>
internal sealed class AutoksiegowanieKpirBackup : IBackupContributor
{
    public string Module => "kpir_autoksiegowanie";

    public int ContractVersion => 1;

    public int Order => 49;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("kpir_autoksiegowanie") { OptionalForeignKeys = ["dokument_id", "wpis_id"], OrderBy = "utworzono_o, id" },
    ];
}
