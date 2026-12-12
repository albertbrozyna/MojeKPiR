using MojeKpir.Application.Security;
using MojeKpir.Application.Webhooki;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Subskrypcje webhooków (sekret re-szyfrowany pod DEK nowej firmy). Dziennik dostaw to dane operacyjne — nie jest odtwarzany.</summary>
internal sealed class WebhookiBackup(IFieldEncryptor encryptor, IBlindIndexer indexer) : IBackupContributor
{
    public string Module => "webhooki";

    public int ContractVersion => 1;

    public int Order => 27;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("webhooki_subskrypcje") { Transformer = new EncryptedColumnTransformer(encryptor, indexer, "sekret_zaszyfrowany", WebhookiSupport.PurposeSekret) },
        new("webhooki_dostawy") { ForeignKeys = ["subskrypcja_id"], ImportFilter = _ => false },
    ];
}
