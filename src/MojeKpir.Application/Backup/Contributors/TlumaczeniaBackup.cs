namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Nadpisania tłumaczeń i język firmy (dane firmy); język konta użytkownika jest osobisty i nie przechodzi do innej firmy.</summary>
internal sealed class TlumaczeniaBackup : IBackupContributor
{
    public string Module => "tlumaczenia";

    public int ContractVersion => 1;

    public int Order => 29;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("tlumaczenia_nadpisania"),
        new("tlumaczenia_jezyk_firmy"),
        // tlumaczenia_jezyk_uzytkownika: preferencja konta (bez tenant_id) — poza zakresem backupu firmy.
    ];
}
