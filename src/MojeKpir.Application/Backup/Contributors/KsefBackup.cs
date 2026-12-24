namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Historia wysyłek do KSeF z niezmiennymi plikami (XML i UPO); po fakturach.</summary>
internal sealed class KsefBackup : IBackupContributor
{
    public string Module => "ksef";

    public int ContractVersion => 1;

    public int Order => 60;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("ksef_polaczenia") { Mode = BackupTableMode.Excluded, Reason = "Poświadczenia KSeF nie opuszczają programu; po przywróceniu właściciel łączy firmę z KSeF od nowa (wtedy ruszą też niedokończone wysyłki)." },
        new("ksef_sesje") { OrderBy = "otwarta_o, id" },
        new("ksef_wysylki") { ForeignKeys = ["faktura_id"], OptionalForeignKeys = ["sesja_id"], UserColumns = ["zlecono_przez"], OrderBy = "zlecono_o, id" },
        new("ksef_pliki") { ForeignKeys = ["wysylka_id"], OrderBy = "utworzono_o, id" },
    ];
}
