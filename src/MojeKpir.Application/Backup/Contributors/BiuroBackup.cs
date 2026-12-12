namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Powiązania z biurami rachunkowymi (ADR-063) są zgodą firmy wobec konkretnego biura i nie przechodzą do innej firmy: po przywróceniu dostęp trzeba przyznać od nowa.</summary>
internal sealed class BiuroBackup : IBackupContributor
{
    public string Module => "biuro";

    public int ContractVersion => 1;

    public int Order => 38;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("biuro_powiazania") { Mode = BackupTableMode.Excluded, Reason = "Zgoda na dostęp biura dotyczy konkretnej firmy i biura; po restore do innej firmy dostęp wymaga nowej zgody właściciela." },
        new("biuro_dostepy") { Mode = BackupTableMode.Excluded, Reason = "Macierz dostępu biura wynika z powiązania (nie jest odtwarzana); po restore biuro nadaje role od nowa." },
    ];
}
