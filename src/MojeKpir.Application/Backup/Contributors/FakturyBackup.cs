namespace MojeKpir.Application.Backup.Contributors;

/// <summary>
/// Faktury sprzedaży (etap 05a-2): nagłówek z migawkami stron, pozycjami i podsumowaniem w jsonb. Wystawione odtwarzane jako wystawione
/// (trigger blokuje tylko UPDATE/DELETE); odwołanie do kontrahenta przemapowywane, a gdy kontrahenta nie ma w archiwum — zostaje migawka nabywcy.
/// </summary>
internal sealed class FakturyBackup : IBackupContributor
{
    public string Module => "faktury";

    public int ContractVersion => 1;

    public int Order => 44;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("faktury") { OptionalForeignKeys = ["kontrahent_id"], OrderBy = "data_wystawienia, id" },
    ];
}
