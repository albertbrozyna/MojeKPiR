namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Ewidencja VAT (etap 08a): zatwierdzone wersje rozliczeń i zapisy, które obejmują (niezmienność dotyczy tylko UPDATE/DELETE).</summary>
internal sealed class VatBackup : IBackupContributor
{
    public string Module => "vat";

    public int ContractVersion => 1;

    public int Order => 48;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("vat_rozliczenia") { OrderBy = "okres_od, wersja" },
        new("vat_ue_informacje") { OrderBy = "miesiac, wersja" },
        new("vat_wplaty") { OrderBy = "data, id" },
        new("vat_zapisy") { ForeignKeys = ["dokument_id", "rozliczenie_id"], OrderBy = "data_vat, id" },
    ];
}
