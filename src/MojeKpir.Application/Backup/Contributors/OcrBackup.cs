using MojeKpir.Application.Ocr;
using MojeKpir.Application.Security;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>
/// Zadania odczytu danych z dokumentów (OCR): szkic (propozycja albo zaakceptowany <c>SzkicDokumentu</c>) jest jawny w archiwum szyfrowanym w całości,
/// a przy restore szyfrowany DEK nowej firmy z kontekstem nowego identyfikatora zadania. Odwołania do załączników i kontrahentów są przemapowywane.
/// </summary>
internal sealed class OcrBackup(IFieldEncryptor encryptor, IBlindIndexer indexer) : IBackupContributor
{
    public string Module => "ocr";

    public int ContractVersion => 1;

    public int Order => 65;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("ocr_zadania")
        {
            ForeignKeys = ["zalacznik_id"],
            OptionalForeignKeys = ["kontrahent_id"],
            UserColumns = ["utworzono_przez", "rozstrzygnieto_przez"],
            Transformer = new EncryptedColumnTransformer(encryptor, indexer, "wynik_zaszyfrowany", OcrSupport.PurposeWynik),
        },
    ];
}
