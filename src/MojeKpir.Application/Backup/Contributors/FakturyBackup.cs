using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Security;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>
/// Faktury sprzedaży (etap 05a-2): nagłówek z migawkami stron, pozycjami i podsumowaniem w jsonb. Wystawione odtwarzane jako wystawione
/// (trigger blokuje tylko UPDATE/DELETE); odwołanie do kontrahenta przemapowywane, a gdy kontrahenta nie ma w archiwum — zostaje migawka nabywcy.
/// </summary>
internal sealed class FakturyBackup(IFieldEncryptor encryptor) : IBackupContributor
{
    public string Module => "faktury";

    public int ContractVersion => 1;

    public int Order => 44;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("faktury") { ForeignKeys = ["korygowana_faktura_id", "zamowienie_id", "proforma_id"], OptionalForeignKeys = ["kontrahent_id"], OrderBy = "nr_korekty DESC, data_wystawienia, id",
            Transformer = new CustomFieldsColumnTransformer(encryptor, FakturaPolaWlasne.EntityType) },
    ];
}
