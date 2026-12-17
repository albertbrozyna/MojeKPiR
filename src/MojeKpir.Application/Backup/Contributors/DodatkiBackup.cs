namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Dane dodatków (ADR-069): dokumenty JSON firmy odtwarzane w całości; po odtworzeniu czyta je tylko dodatek o tym samym id.</summary>
internal sealed class DodatkiBackup : IBackupContributor
{
    public string Module => "dodatki";

    public int ContractVersion => 1;

    public int Order => 95;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("dodatki_rekordy"),
    ];
}
