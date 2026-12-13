namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Wymiana danych: profile mapowań i historia importów (odcisk idempotencji zachowany — ponowny import tego samego pliku po restore nadal zwraca istniejący wpis).</summary>
internal sealed class WymianaBackup : IBackupContributor
{
    public string Module => "wymiana";

    public int ContractVersion => 1;

    public int Order => 62;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("profile_wymiany"),
        new("importy_wymiany") { OptionalForeignKeys = ["profil_id"], UserColumns = ["zaimportowal_id"] },
        new("zadania_eksportu")
        {
            Mode = BackupTableMode.Excluded,
            Reason = "Zadania eksportu to krótkotrwałe zlecenia z plikiem wyniku (dane już istnieją w źródłowych encjach, wygasają po kilku godzinach); po restore powstają od nowa.",
        },
    ];
}
