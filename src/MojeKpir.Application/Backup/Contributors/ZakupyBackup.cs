using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Security;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Dokumenty zakupu i kategorie kosztów firmy (etap 05c); wbudowane kategorie pochodzą z danych reguł i nie trafiają do archiwum.</summary>
internal sealed class ZakupyBackup(IFieldEncryptor encryptor) : IBackupContributor
{
    public string Module => "zakupy";

    public int ContractVersion => 1;

    public int Order => 45;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("kategorie_kosztow") { OrderBy = "kod" },
        new("dokumenty_zakupu")
        {
            ForeignKeys = ["korygowany_id"], OptionalForeignKeys = ["kontrahent_id"], OrderBy = "korygowany_id DESC, data_wystawienia, id", // najpierw dokumenty pierwotne
            Transformer = new CustomFieldsColumnTransformer(encryptor, ZakupPolaWlasne.EntityType),
        },
    ];
}
