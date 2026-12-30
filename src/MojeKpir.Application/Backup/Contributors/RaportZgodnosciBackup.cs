namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Raport zgodności: pakiety dowodowe są wynikiem pochodnym i kluczem podpisu owiniętym DEK tenanta — nie są kopiowane do archiwum.</summary>
internal sealed class RaportZgodnosciBackup : IBackupContributor
{
    public string Module => "raport_zgodnosci";

    public int ContractVersion => 1;

    public int Order => 63;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("zlecenia_raportu_zgodnosci")
        {
            Mode = BackupTableMode.Excluded,
            Reason = "Pakiety dowodowe powstają z danych źródłowych na żądanie; klucz podpisu jest owinięty kluczem tenanta źródłowego i po przywróceniu do innej firmy byłby bezużyteczny — pakiet generuje się od nowa.",
        },
    ];
}
