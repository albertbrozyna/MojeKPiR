namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Ustawienia wydruków (wszystkie wersje) i historia wysyłek faktur; po załącznikach, bo logo wskazuje załącznik.</summary>
internal sealed class WydrukiBackup : IBackupContributor
{
    public string Module => "wydruki";

    public int ContractVersion => 1;

    public int Order => 55;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("wydruki_ustawienia") { OptionalForeignKeys = ["logo_zalacznik_id"], OrderBy = "wersja" },
        new("faktury_wysylki") { ForeignKeys = ["faktura_id"], OrderBy = "zlecono_o, id" },
    ];
}
