using MojeKpir.Application.Pojazdy;
using MojeKpir.Application.Security;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Pojazdy z osią używania i zamknięciami ewidencji oraz wpisy przebiegu (etap 10b); po środkach trwałych, do których się odwołują.</summary>
internal sealed class PojazdyBackup(IFieldEncryptor encryptor) : IBackupContributor
{
    public string Module => "pojazdy";

    public int ContractVersion => 1;

    public int Order => 50;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("pojazdy")
        {
            OptionalForeignKeys = ["srodek_trwaly_id"], OrderBy = "numer_rejestracyjny, id", Transformer = new CustomFieldsColumnTransformer(encryptor, PojazdySupport.TypZasobu),
        },
        new("pojazdy_przejazdy") { ForeignKeys = ["pojazd_id"], OrderBy = "data, id" },
        new("pojazdy_korekty_vat") { ForeignKeys = ["pojazd_id"], OrderBy = "miesiac, id" },
    ];
}
