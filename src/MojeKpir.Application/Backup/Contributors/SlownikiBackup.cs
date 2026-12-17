namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Słowniki własne firmy (ADR-068): przywracane przed modułami, których pola własne zapisują kody pozycji słowników.</summary>
internal sealed class SlownikiBackup : IBackupContributor
{
    public string Module => "slowniki";

    public int ContractVersion => 1;

    public int Order => 21;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("slowniki_wlasne"),
    ];
}
