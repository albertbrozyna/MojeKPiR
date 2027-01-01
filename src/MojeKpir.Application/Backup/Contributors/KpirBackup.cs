namespace MojeKpir.Application.Backup.Contributors;

/// <summary>
/// Księga przychodów i rozchodów: zapisy (z Lp — zaksięgowane odtwarzane jako zaksięgowane, trigger blokuje tylko UPDATE/DELETE), historia wersji treści,
/// stan okresów i liczniki Lp (spójne z odtworzonymi zapisami).
/// </summary>
internal sealed class KpirBackup : IBackupContributor
{
    public string Module => "kpir";

    public int ContractVersion => 1;

    public int Order => 45;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("kpir_wpisy") { ForeignKeys = ["powiazany_wpis_id"], OptionalForeignKeys = ["dokument_zrodlowy_id"], OrderBy = "rok, id" },
        new("kpir_wpisy_wersje") { ForeignKeys = ["wpis_id"], UserColumns = ["zastapil_uzytkownik_id"], OrderBy = "wpis_id, wersja" },
        new("kpir_okresy") { OrderBy = "rok, miesiac" },
        new("kpir_lp_liczniki") { PrimaryKey = null, OrderBy = "rok, miesiac" },
    ];
}
