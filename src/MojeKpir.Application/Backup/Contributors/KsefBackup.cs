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
        new("ksef_certyfikaty_offline") { Mode = BackupTableMode.Excluded, Reason = "Certyfikat z kluczem nie opuszcza programu; po przywróceniu właściciel dodaje go od nowa. Wystawione faktury mają gotowy KOD II." },
        new("ksef_komunikaty") { UserColumns = ["wprowadzil_kto"], OrderBy = "wprowadzono_o, id" },
        new("ksef_offline") { ForeignKeys = ["faktura_id", "wysylka_id"], OptionalForeignKeys = ["komunikat_id"], UserColumns = ["wystawil_kto"], OrderBy = "wystawiono_o, id" },
        new("ksef_importy") { Mode = BackupTableMode.Excluded, Reason = "Pobieranie działa tylko z połączeniem KSeF, a ono nie jest w kopii; po jego dodaniu firma włącza pobieranie od wybranego dnia, a znane faktury nie powtórzą się." },
        new("ksef_zakupy") { OptionalForeignKeys = ["dokument_id"], UserColumns = ["rozpatrzyl_kto"], OrderBy = "wykryto_o, id" },
        new("ksef_zakupy_pliki") { ForeignKeys = ["faktura_id"], OrderBy = "pobrano_o, id" },
        new("ksef_sprzedaz") { OrderBy = "wykryto_o, id" },
        new("ksef_wyjasnienia") { OptionalForeignKeys = ["obiekt_id", "drugi_id"], UserColumns = ["kto", "cofnal_kto"], OrderBy = "kiedy_o, id" },
    ];
}
