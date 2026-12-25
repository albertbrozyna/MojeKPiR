using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ksef;

public readonly record struct ImportKsefId(Guid Value) : IStronglyTypedId;

[EventContract("ksef.purchase_import_configured", 1)]
public sealed record ImportKsefSkonfigurowany(Guid TenantId, string Srodowisko, bool Automatyczny) : IDomainEvent;

/// <summary>Przebieg pobierania wykrył faktury, których firma jeszcze nie widziała; <paramref name="Przebieg"/> — kolejny numer przebiegu.</summary>
[EventContract("ksef.purchase_invoices_detected", 1)]
public sealed record NoweFakturyZakupuKsef(Guid TenantId, Guid ImportId, string Srodowisko, int Liczba, int Przebieg) : IDomainEvent;

/// <summary>Która lista faktur KSeF: firma jako nabywca (podmiot 2) albo jako sprzedawca (podmiot 1). Punkt kontynuacji jest osobny dla każdej z nich.</summary>
public enum ZakresImportuKsef
{
    Zakup = 1,

    /// <summary>Same dane z listy, bez plików — służą uzgodnieniu (ADR-101).</summary>
    Sprzedaz = 2,
}

/// <summary>
/// Stan pobierania listy faktur dla firmy, środowiska i zakresu (ADR-097, ADR-101). <see cref="Punkt"/> to chwila trwałego zapisu w KSeF, do której firma ma na pewno wszystkie faktury:
/// przesuwa się wyłącznie razem z zapisem faktur (ta sama transakcja) i nigdy się nie cofa, chyba że człowiek wybierze wcześniejszy dzień początkowy albo zmieni się NIP.
/// </summary>
public sealed class ImportKsef : AggregateRoot<ImportKsefId>, ITenantOwned
{
    public const int MaksOpisuBledu = 500;
    public const int MaksKategorii = 64;

    /// <summary>Dokumentacja KSeF: cyklicznie nie częściej niż co 15 minut na podmiot.</summary>
    public const int MinInterwal = 15;
    public const int MaksInterwal = 1440;

    /// <summary>Przebieg bez postępu po tym czasie uznajemy za przerwany i zaczynamy od <see cref="Punkt"/>.</summary>
    public static readonly TimeSpan Dzierzawa = TimeSpan.FromMinutes(10);

    private ImportKsef()
        : base(new ImportKsefId(Guid.AllBitsSet))
    {
    }

    private ImportKsef(ImportKsefId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public SrodowiskoKsef Srodowisko { get; private set; }

    public ZakresImportuKsef Zakres { get; private set; } = ZakresImportuKsef.Zakup;

    /// <summary>NIP firmy, którego dotyczy <see cref="Punkt"/>.</summary>
    public string Nip { get; private set; } = string.Empty;

    /// <summary>Pobieranie cykliczne; domyślnie wyłączone — ręczne działa niezależnie.</summary>
    public bool Automatyczny { get; private set; }

    public DateOnly OdDnia { get; private set; }

    public int InterwalMinut { get; private set; }

    public string? DomyslnaKategoria { get; private set; }

    public DateTimeOffset Punkt { get; private set; }

    /// <summary>Ostatni znacznik HWM podany przez KSeF.</summary>
    public DateTimeOffset? Hwm { get; private set; }

    /// <summary>Kiedy program ma się zająć pobieraniem; <c>null</c> — nic nie zaplanowano.</summary>
    public DateTimeOffset? NastepnyO { get; private set; }

    /// <summary>KSeF odmówił z powodu limitu żądań; przed tą chwilą nie wysyłamy nic, także na życzenie użytkownika.</summary>
    public DateTimeOffset? WstrzymanyDo { get; private set; }

    /// <summary>Trwa przebieg innej instancji programu.</summary>
    public DateTimeOffset? ZajetyDo { get; private set; }

    public int Przebieg { get; private set; }

    public DateTimeOffset? RozpoczetyO { get; private set; }

    /// <summary>Ostatni przebieg, po którym lista była kompletna do znacznika HWM.</summary>
    public DateTimeOffset? KompletnyO { get; private set; }

    /// <summary>Wykryte faktury, o których jeszcze nie powiadomiono.</summary>
    public int Nowe { get; private set; }

    /// <summary>Kolejne nieudane przebiegi.</summary>
    public int Proby { get; private set; }

    public int? KodBledu { get; private set; }

    public string? OpisBledu { get; private set; }

    public Guid? ZleconoPrzez { get; private set; }

    /// <summary>Stan początkowy: pobieranie automatyczne wyłączone, nic nie zaplanowano.</summary>
    /// <param name="id">Identyfikator.</param>
    /// <param name="tenantId">Firma.</param>
    /// <param name="srodowisko">Środowisko KSeF.</param>
    /// <param name="nip">NIP z połączenia.</param>
    /// <param name="odDnia">Od którego dnia pobierać.</param>
    /// <param name="zakres">Zakupy albo sprzedaż.</param>
    public static ImportKsef Utworz(ImportKsefId id, TenantId tenantId, SrodowiskoKsef srodowisko, string nip, DateOnly odDnia, ZakresImportuKsef zakres = ZakresImportuKsef.Zakup) => new(id)
    {
        TenantId = tenantId, Srodowisko = srodowisko, Zakres = zakres, Nip = nip, OdDnia = odDnia, InterwalMinut = 60, Punkt = Poczatek(odDnia),
    };

    public Result Ustaw(bool automatyczny, DateOnly odDnia, int interwalMinut, string? domyslnaKategoria, DateTimeOffset teraz)
    {
        if (interwalMinut is < MinInterwal or > MaksInterwal)
        {
            return Error.Validation("ksef.import_interwal", "Odstęp między pobraniami: od 15 minut do doby.", new Dictionary<string, string[]> { ["interwalMinut"] = ["Odstęp między pobraniami: od 15 minut do doby."] });
        }

        if (odDnia != OdDnia)
        {
            // Wcześniejszy dzień: czytamy zakres od nowa (znane faktury odsiewa numer KSeF). Późniejszy: nie cofamy się przed osiągnięty punkt.
            var poczatek = Poczatek(odDnia);
            Punkt = odDnia < OdDnia || poczatek > Punkt ? poczatek : Punkt;
            OdDnia = odDnia;
        }

        var (wlaczono, wylaczono) = (automatyczny && !Automatyczny, !automatyczny && Automatyczny);
        (Automatyczny, InterwalMinut, DomyslnaKategoria) = (automatyczny, interwalMinut, TekstKsef.Skroc(domyslnaKategoria, MaksKategorii));
        if (wlaczono)
        {
            Zaplanuj(teraz);
        }
        else if (wylaczono)
        {
            NastepnyO = null;
        }

        Raise(new ImportKsefSkonfigurowany(TenantId.Value, Srodowisko.ToString(), automatyczny));
        return Result.Success();
    }

    /// <summary>Zlecenie człowieka. Respektuje wstrzymanie przez KSeF i najmniejszy odstęp między przebiegami, więc klikanie nie wyczerpie limitu żądań.</summary>
    public void Zlec(Guid? przez, TimeSpan odstep, DateTimeOffset teraz)
    {
        ZleconoPrzez = przez;
        Proby = 0;
        Zaplanuj(RozpoczetyO + odstep is { } najwczesniej && najwczesniej > teraz ? najwczesniej : teraz);
    }

    public bool CzasNaPrzebieg(DateTimeOffset teraz) => NastepnyO <= teraz && !(WstrzymanyDo > teraz) && !CzyZajety(teraz);

    public bool CzyZajety(DateTimeOffset teraz) => ZajetyDo > teraz;

    /// <summary>Firma zmieniła NIP: punkt dotyczył innego nabywcy, więc zaczynamy od dnia początkowego.</summary>
    public void DopasujNip(string nip)
    {
        if (Nip != nip)
        {
            (Nip, Punkt, Hwm, KompletnyO) = (nip, Poczatek(OdDnia), null, null);
        }
    }

    public void Rozpocznij(DateTimeOffset teraz)
    {
        if (!CzasNaPrzebieg(teraz))
        {
            throw new InvalidOperationException("Przebieg pobierania nie jest zaplanowany.");
        }

        Przebieg++;
        (RozpoczetyO, ZajetyDo) = (teraz, teraz + Dzierzawa);
    }

    /// <summary>Zapisano stronę: faktury do <paramref name="ostatnia"/> są w bazie. Następne żądanie po awarii zacznie się w tym miejscu.</summary>
    public void ZapiszStrone(int nowe, DateTimeOffset? ostatnia, DateTimeOffset? hwm, DateTimeOffset teraz)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(nowe);
        Nowe += nowe;
        Hwm = hwm is { } h ? Mikrosekundy(h) : Hwm;
        Przesun(ostatnia);
        ZajetyDo = teraz + Dzierzawa;
    }

    /// <summary>Odczytano całe okno: wszystko do <paramref name="granica"/> (znacznik HWM albo koniec okna) jest kompletne.</summary>
    public void ZamknijOkno(DateTimeOffset? granica) => Przesun(granica);

    public void Przedluz(DateTimeOffset teraz) => ZajetyDo = teraz + Dzierzawa;

    /// <summary>Koniec udanego przebiegu.</summary>
    /// <param name="kompletny">Lista sięga znacznika HWM.</param>
    /// <param name="dalszyCiag">Kiedy dokończyć (kolejne strony albo pliki); <c>null</c> — nie ma czego.</param>
    /// <param name="teraz">Bieżąca chwila.</param>
    public void Zakoncz(bool kompletny, DateTimeOffset? dalszyCiag, DateTimeOffset teraz)
    {
        KompletnyO = kompletny ? teraz : KompletnyO;
        (Proby, KodBledu, OpisBledu, WstrzymanyDo) = (0, null, null, null);
        DateTimeOffset? cykl = Automatyczny ? teraz.AddMinutes(InterwalMinut) : null;
        Zwolnij(cykl is null || dalszyCiag < cykl ? dalszyCiag ?? cykl : cykl);
    }

    /// <summary>Limit żądań KSeF: nic nie wysyłamy przed podaną chwilą, a potem wracamy do przerwanego miejsca.</summary>
    public void Wstrzymaj(string? opis, DateTimeOffset doKiedy)
    {
        (KodBledu, OpisBledu, WstrzymanyDo) = (429, TekstKsef.Skroc(opis, MaksOpisuBledu), doKiedy);
        Zwolnij(doKiedy);
    }

    /// <summary>Przebieg się nie udał. Pobieranie ręczne po wyczerpaniu prób czeka na człowieka, automatyczne próbuje dalej.</summary>
    public void Niepowodzenie(int? kod, string? opis, DateTimeOffset nastepnaProba, int maksProb)
    {
        Proby++;
        (KodBledu, OpisBledu) = (kod, TekstKsef.Skroc(opis, MaksOpisuBledu));
        Zwolnij(Automatyczny || Proby < maksProb ? nastepnaProba : null);
    }

    /// <summary>Północ w Polsce wypada o 22:00 albo 23:00 UTC poprzedniego dnia; wcześniejsza z nich nie pominie żadnej faktury.</summary>
    private static DateTimeOffset Poczatek(DateOnly dzien) => new DateTimeOffset(dzien, TimeOnly.MinValue, TimeSpan.Zero).AddHours(-2);

    /// <summary>Baza przechowuje mikrosekundy. Zaokrąglenie w dół powtórzy najwyżej znaną fakturę, w górę mogłoby zgubić nową.</summary>
    private static DateTimeOffset Mikrosekundy(DateTimeOffset t) => new(t.UtcTicks - (t.UtcTicks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);

    private void Przesun(DateTimeOffset? cel)
    {
        if (cel is { } c && Mikrosekundy(c) is var nowy && nowy > Punkt)
        {
            Punkt = nowy;
        }
    }

    private void Zaplanuj(DateTimeOffset kiedy) => NastepnyO = WstrzymanyDo > kiedy ? WstrzymanyDo : kiedy;

    private void Zwolnij(DateTimeOffset? nastepny)
    {
        (NastepnyO, ZajetyDo) = (nastepny, null);
        if (Nowe > 0 && Zakres == ZakresImportuKsef.Zakup)
        {
            Raise(new NoweFakturyZakupuKsef(TenantId.Value, Id.Value, Srodowisko.ToString(), Nowe, Przebieg));
        }

        Nowe = 0;
    }
}
