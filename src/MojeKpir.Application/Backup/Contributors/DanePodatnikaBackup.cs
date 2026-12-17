using MojeKpir.Application.Firmy;
using MojeKpir.Application.Security;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Dane podatnika (etap 07c-2): dane osobowe jawne w archiwum (archiwum jest szyfrowane jako całość), przy restore szyfrowane ponownie.</summary>
internal sealed class DanePodatnikaBackup(IFieldEncryptor encryptor, IBlindIndexer indexer) : IBackupContributor
{
    public string Module => "firma_podatnik";

    public int ContractVersion => 1;

    public int Order => 22;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("firma_dane_podatnika")
        {
            Transformer = new EncryptedColumnTransformer(encryptor, indexer, "dane_osobowe_zaszyfrowane", DanePodatnikaSupport.Purpose),
        },
    ];
}
