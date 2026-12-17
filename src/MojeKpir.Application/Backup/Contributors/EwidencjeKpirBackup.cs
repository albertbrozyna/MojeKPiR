namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Ewidencje towarzyszące księdze (etap 07b-1): ewidencje sprzedaży (pozycje i odwołania do zapisów księgi w jsonb), faktury kasowe, metoda kasowa.</summary>
internal sealed class EwidencjeKpirBackup : IBackupContributor
{
    public string Module => "kpir_ewidencje";

    public int ContractVersion => 1;

    public int Order => 48;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("kpir_ewidencje_sprzedazy") { OrderBy = "rok, miesiac, rodzaj, id" },
        new("kpir_faktury_kasowe") { OrderBy = "rok, data_wystawienia, id" },
        new("kpir_metoda_kasowa") { OrderBy = "rok, id" },
    ];
}
