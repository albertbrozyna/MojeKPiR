namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Ewidencja środków trwałych i WNiP (etap 10a): karty z zmianami wartości i odpisami (z odwołaniami do zapisów księgi) w jsonb.</summary>
internal sealed class SrodkiTrwaleBackup : IBackupContributor
{
    public string Module => "srodki_trwale";

    public int ContractVersion => 1;

    public int Order => 49;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("srodki_trwale") { OrderBy = "numer_inwentarzowy, id" },
    ];
}
