namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Archiwum plików JPK (treść XML, skrót SHA-256, status wysyłki) — niemutowalne po utworzeniu (ADR-067), więc przywracane jako gotowe wiersze.</summary>
internal sealed class PlikiJpkBackup : IBackupContributor
{
    public string Module => "jpk";

    public int ContractVersion => 1;

    public int Order => 47;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("pliki_jpk") { OrderBy = "rok, wygenerowano_o, id" },
    ];
}
