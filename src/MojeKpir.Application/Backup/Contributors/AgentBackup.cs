namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Sesje agenta są osobiste (identyfikatory kont), zaszyfrowane kluczem firmy i krótkotrwałe (retencja) — nie są częścią kopii zapasowej firmy.</summary>
internal sealed class AgentBackup : IBackupContributor
{
    public string Module => "agent";

    public int ContractVersion => 1;

    public int Order => 29;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("agent_sesje") { Mode = BackupTableMode.Excluded, Reason = "Sesje agenta są osobiste (konta użytkowników), zawierają zaszyfrowany transkrypt i obrazy sprzed zmian oraz są krótkotrwałe (retencja); po restore powstają od nowa." },
    ];
}
