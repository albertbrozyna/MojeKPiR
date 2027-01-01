using MojeKpir.Application.Security;
using MojeKpir.Application.SrodkiTrwale;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Ewidencja środków trwałych i WNiP (etap 10a): karty ze zmianami wartości i odpisami w jsonb. Odwołania odpisów do zapisów księgi dostają nowe ID, więc naliczenie nie powtórzy odpisu.</summary>
internal sealed class SrodkiTrwaleBackup(IFieldEncryptor encryptor) : IBackupContributor
{
    public string Module => "srodki_trwale";

    public int ContractVersion => 1;

    public int Order => 49;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("srodki_trwale")
        {
            OptionalForeignKeys = ["wpis_kpir_zbycia_id"], OrderBy = "numer_inwentarzowy, id", Transformer = new CustomFieldsColumnTransformer(encryptor, SrodekTrwalyPolaWlasne.EntityType),
        },
        new("amortyzacja_automat") { UserColumns = ["zmienil_id"] },
    ];
}
