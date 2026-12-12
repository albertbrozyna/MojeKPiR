using MojeKpir.Application.Katalog;
using MojeKpir.Application.Security;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Katalog towarów i usług: pozycje wraz z polami własnymi (wartości zaszyfrowane są jawne w archiwum szyfrowanym w całości, po restore szyfrowane kluczem nowej firmy).</summary>
internal sealed class KatalogBackup(IFieldEncryptor encryptor) : IBackupContributor
{
    public string Module => "katalog";

    public int ContractVersion => 1;

    public int Order => 32;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("pozycje_katalogu") { Transformer = new CustomFieldsColumnTransformer(encryptor, KatalogPolaWlasne.EntityType) },
    ];
}
