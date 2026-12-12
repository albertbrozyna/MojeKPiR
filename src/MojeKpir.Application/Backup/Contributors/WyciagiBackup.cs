using MojeKpir.Application.Security;
using MojeKpir.Application.Wyciagi;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>
/// Wyciągi bankowe: importy (z odwołaniem do rachunku firmy i załącznika z plikiem źródłowym), transakcje (IBAN kontrahenta jawny w archiwum szyfrowanym
/// w całości, po restore szyfrowany kluczem nowej firmy z przeliczonym indeksem ślepym; hash deduplikacji jest zachowany, więc ponowny import nakładających się
/// plików nadal pomija duplikaty) i profile CSV.
/// </summary>
internal sealed class WyciagiBackup(IFieldEncryptor encryptor, IBlindIndexer indexer) : IBackupContributor
{
    public string Module => "wyciagi";

    public int ContractVersion => 1;

    public int Order => 60;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("importy_wyciagow") { ForeignKeys = ["rachunek_firmy_id"], OptionalForeignKeys = ["zalacznik_id"], UserColumns = ["zaimportowal_id"] },
        new("transakcje_bankowe")
        {
            ForeignKeys = ["import_id", "rachunek_firmy_id"],
            OrderBy = "import_id, lp",
            Transformer = new EncryptedColumnTransformer(encryptor, indexer, "kontrahent_iban_zaszyfrowany", WyciagiSupport.PurposeIban, "kontrahent_iban_indeks", WyciagiSupport.PurposeIbanIndeks),
        },
        new("profile_csv"),
    ];
}
