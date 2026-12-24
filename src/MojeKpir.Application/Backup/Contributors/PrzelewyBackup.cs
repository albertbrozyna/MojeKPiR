using MojeKpir.Application.Przelewy;
using MojeKpir.Application.Security;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Paczki przelewów z pozycjami i plikami oraz ustawienia. Numery rachunków i pliki są po odtworzeniu szyfrowane kluczem nowej firmy; skrót pliku się nie zmienia.</summary>
internal sealed class PrzelewyBackup(IFieldEncryptor encryptor, IBlindIndexer indexer) : IBackupContributor
{
    public string Module => "przelewy";

    public int ContractVersion => 1;

    public int Order => 61;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        // Rachunek firmy, kontrahenta albo zapłata mogły zostać usunięte po utworzeniu paczki — pozycja jest migawką, więc powiązania są opcjonalne.
        new("paczki_przelewow") { OptionalForeignKeys = ["rachunek_firmy_id"], UserColumns = ["utworzyl_id", "wygenerowal_id"], OrderBy = "utworzono_o, id" },
        new("paczki_pozycje")
        {
            ForeignKeys = ["paczka_id"],
            OptionalForeignKeys = ["rozrachunek_id", "kontrahent_id", "rachunek_kontrahenta_id", "zapis_id"],
            UserColumns = ["akceptacja_uzytkownik_id"],
            OrderBy = "paczka_id, lp",
            Transformer = new EncryptedColumnTransformer(encryptor, indexer, "rachunek_zaszyfrowany", PrzelewySupport.PurposeRachunek),
        },
        new("paczki_pliki") { ForeignKeys = ["paczka_id"], Transformer = new EncryptedColumnTransformer(encryptor, indexer, "tresc_zaszyfrowana", PrzelewySupport.PurposePlik) },
        new("przelewy_ustawienia") { Transformer = new EncryptedColumnTransformer(encryptor, indexer, "rachunek_zus_zaszyfrowany", PrzelewySupport.PurposeZus) },
    ];
}
