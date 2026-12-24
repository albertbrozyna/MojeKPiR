using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.PolaWlasne.Hosts;
using MojeKpir.Application.Security;

namespace MojeKpir.Application.Backup.Contributors;

internal sealed class KontrahenciBackup(IFieldEncryptor encryptor, IBlindIndexer indexer) : IBackupContributor
{
    public string Module => "kontrahenci";

    public int ContractVersion => 1;

    public int Order => 30;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("kontrahenci") { Transformer = new CustomFieldsColumnTransformer(encryptor, KontrahentPolaWlasne.EntityType) },
        new("kontrahent_rachunki")
        {
            ForeignKeys = ["kontrahent_id"],
            Transformer = new EncryptedColumnTransformer(encryptor, indexer, "numer_zaszyfrowany", KontrahenciSupport.PurposeNumer, "numer_indeks", KontrahenciSupport.PurposeIndeks),
        },
        new("weryfikacje_kontrahentow") { ForeignKeys = ["kontrahent_id"], OptionalForeignKeys = ["rachunek_id"], OrderBy = "wykonano_o, id" },
    ];
}

internal sealed class FirmyBackup(IFieldEncryptor encryptor, IBlindIndexer indexer) : IBackupContributor
{
    public string Module => "firmy";

    public int ContractVersion => 1;

    public int Order => 20;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("firmy"),
        new("firma_ustawienia") { ForeignKeys = ["firma_id"] },
        new("firma_ulgi"),
        new("stany_poczatkowe"),
        new("firma_rachunki")
        {
            Transformer = new EncryptedColumnTransformer(encryptor, indexer, "iban_zaszyfrowany", RachunkiSupport.PurposeIban, "iban_indeks", RachunkiSupport.PurposeIndeks),
        },
    ];
}

internal sealed class NumeracjaBackup : IBackupContributor
{
    public string Module => "numeracja";

    public int ContractVersion => 1;

    public int Order => 40;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("serie_numeracji"),
        new("serie_numeracji_liczniki") { PrimaryKey = null, ForeignKeys = ["seria_id"], OrderBy = "seria_id, okres" },
    ];
}

internal sealed class PolaWlasneBackup : IBackupContributor
{
    public string Module => "pola_wlasne";

    public int ContractVersion => 1;

    public int Order => 25;

    public IReadOnlyList<BackupTable> Tables { get; } = [new("pola_wlasne_definicje")];
}

internal sealed class AkcjeBackup(IFieldEncryptor encryptor, IBlindIndexer indexer) : IBackupContributor
{
    public string Module => "akcje";

    public int ContractVersion => 1;

    public int Order => 26;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        // Dostosowania per użytkownik dotyczą kont spoza archiwum — odtwarzane są tylko dostosowania ogólne (uzytkownik_id IS NULL).
        new("akcje_dostosowania") { ImportFilter = row => row["uzytkownik_id"] is null },
        new("akcje_wlasne") { Transformer = new EncryptedColumnTransformer(encryptor, indexer, "sekret_zaszyfrowany", "akcja-wlasna-sekret") },
    ];
}
