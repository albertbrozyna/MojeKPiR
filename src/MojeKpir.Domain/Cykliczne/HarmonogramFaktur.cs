using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Cykliczne;

public readonly record struct HarmonogramFakturId(Guid Value) : IStronglyTypedId;

[EventContract("faktury_cykliczne.schedule_suspended", 1)]
public sealed record HarmonogramWstrzymany(Guid TenantId, Guid HarmonogramId, string Kod) : IDomainEvent;

[EventContract("faktury_cykliczne.automation_changed", 1)]
public sealed record AutomatHarmonogramuZmieniony(Guid TenantId, Guid HarmonogramId, string Tryb, bool Potwierdzony) : IDomainEvent;

public enum StatusHarmonogramu
{
    /// <summary>Przygotowany (także przez agenta) — nic nie tworzy, dopóki człowiek go nie uruchomi.</summary>
    Roboczy = 1,
    Aktywny = 2,
    Wstrzymany = 3,
    Zakonczony = 4,
}

public enum TrybHarmonogramu
{
    Szkic = 1,
    Wystaw = 2,
    WystawIWyslij = 3,
}

/// <summary>
/// Zgoda człowieka na wystawianie bez sprawdzania. <see cref="Odcisk"/> to skrót danych, które widział przy potwierdzeniu (treść, kontrahent, ceny z katalogu) —
/// gdy przestaje się zgadzać, automat zostawia szkic.
/// </summary>
public sealed record PotwierdzenieAutomatu(Guid UzytkownikId, DateTimeOffset O, string Odcisk);

/// <summary>Powód wstrzymania albo ostatniego nieudanego przebiegu; <see cref="Opis"/> pochodzi z komunikatu błędu.</summary>
public sealed record PowodHarmonogramu(string Kod, string? Opis, DateTimeOffset O);

public sealed record DaneHarmonogramu(string? Nazwa, Guid KontrahentId, RytmHarmonogramu Rytm, int? LiczbaWystawien, TrescFakturyCyklicznej Tresc);

public static class BledyHarmonogramu
{
    public static readonly Error NieRoboczy = Error.BusinessRule("cykliczne.nie_roboczy", "To można zrobić tylko z harmonogramem roboczym.");
    public static readonly Error NieAktywny = Error.BusinessRule("cykliczne.nie_aktywny", "Harmonogram nie jest aktywny.");
    public static readonly Error NieWstrzymany = Error.BusinessRule("cykliczne.nie_wstrzymany", "Harmonogram nie jest wstrzymany.");
    public static readonly Error Zakonczony = Error.BusinessRule("cykliczne.zakonczony", "Harmonogram jest zakończony — zmień datę końca albo liczbę faktur, żeby go wznowić.");
    public static readonly Error BrakTerminow = Error.BusinessRule("cykliczne.brak_terminow", "Harmonogram nie ma już żadnego terminu — sprawdź datę końca i liczbę faktur.");
    public static readonly Error NieznanyTermin = Error.Validation(
        "cykliczne.nieznany_termin", "Harmonogram nie ma takiego terminu.", new Dictionary<string, string[]> { ["termin"] = ["Wybierz termin z podglądu."] });
    public static readonly Error NicDoPotwierdzenia = Error.BusinessRule("cykliczne.automat_wylaczony", "Automatyczne wystawianie nie jest włączone.");
}

/// <summary>
/// Harmonogram faktur cyklicznych (ADR-104). Najbliższy nierozliczony termin wskazuje <see cref="NastepnyTermin"/>; każdy termin kończy się fakturą albo pominięciem
/// i dopiero wtedy wskaźnik idzie dalej. Domyślnie powstają szkice; automat działa tylko z aktualnym <see cref="Potwierdzenie"/>.
/// </summary>
public sealed class HarmonogramFaktur : AggregateRoot<HarmonogramFakturId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNazwy = 120;
    public const int MaksymalnaDlugoscKodu = 100;
    public const int MaksymalnaDlugoscOpisu = 500;
    public const int MaksLiczbaWystawien = 1000;
    public const int MaksPominietych = 60;

    /// <summary>O tyle dni najwyżej przesuwa termin kalendarz dni roboczych (<see cref="Kalendarz.DzienRoboczy"/>).</summary>
    private const int ZapasPrzesuniecia = 31;

    private List<DateOnly> _pominiete = [];

    private HarmonogramFaktur()
        : base(new HarmonogramFakturId(Guid.AllBitsSet))
    {
    }

    private HarmonogramFaktur(HarmonogramFakturId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    public Guid KontrahentId { get; private set; }

    public RytmHarmonogramu Rytm { get; private set; } = null!;

    /// <summary>Po tylu fakturach harmonogram się kończy (pominięte terminy się nie liczą).</summary>
    public int? LiczbaWystawien { get; private set; }

    public TrescFakturyCyklicznej Tresc { get; private set; } = null!;

    public StatusHarmonogramu Status { get; private set; }

    public TrybHarmonogramu Tryb { get; private set; } = TrybHarmonogramu.Szkic;

    public PotwierdzenieAutomatu? Potwierdzenie { get; private set; }

    /// <summary>Terminy, których użytkownik nie chce; zostają na liście do dnia, w którym powstałaby faktura.</summary>
    public IReadOnlyList<DateOnly> Pominiete => _pominiete;

    public DateOnly? NastepnyTermin { get; private set; }

    /// <summary>Dzień wystawienia dla <see cref="NastepnyTermin"/>.</summary>
    public DateOnly? NastepnaData { get; private set; }

    /// <summary>Ile faktur (także szkiców) już powstało.</summary>
    public int Wystawiono { get; private set; }

    /// <summary>Początek ostatniego rozliczonego okresu — po zmianie rytmu ten sam okres nie zostanie zafakturowany drugi raz.</summary>
    public DateOnly? OstatniOkresOd { get; private set; }

    /// <summary>Ostatni termin zapisany w historii; nowe terminy są zawsze późniejsze, także po zmianie rytmu.</summary>
    public DateOnly? OstatniTermin { get; private set; }

    public PowodHarmonogramu? Powod { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public Guid? UtworzylId { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    /// <summary>Tryb, który naprawdę obowiązuje: bez aktualnego potwierdzenia zawsze szkic.</summary>
    public TrybHarmonogramu TrybObowiazujacy => Potwierdzenie is null ? TrybHarmonogramu.Szkic : Tryb;

    public bool WymagaPotwierdzenia => Tryb != TrybHarmonogramu.Szkic && Potwierdzenie is null;

    public static Result<HarmonogramFaktur> Utworz(
        HarmonogramFakturId id, TenantId tenantId, DaneHarmonogramu dane, DateOnly dzis, Func<DateOnly, bool> czyWolny, Guid? autor, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var h = new HarmonogramFaktur(id) { TenantId = tenantId, Status = StatusHarmonogramu.Roboczy, UtworzonoO = teraz, UtworzylId = autor };
        var bledy = Sprawdz(dane);
        if (dane.Rytm.Poczatek < dzis)
        {
            bledy["dataPoczatku"] = ["Data początku nie może być wcześniejsza niż dzisiaj — harmonogram nie wystawia faktur wstecz."];
        }

        if (bledy.Count > 0)
        {
            return Niepoprawny(bledy);
        }

        h.Zapisz(dane, teraz);
        h.UstawNastepny(h.OdDnia(dzis, czyWolny));
        return h.NastepnyTermin is null ? BledyHarmonogramu.BrakTerminow : h;
    }

    /// <summary>
    /// Zmienia dane. Nowy rytm liczy się od dzisiaj, więc zaległe terminy starego rytmu wracają w wyniku jako pominięte (do zapisania w historii).
    /// Każda zmiana poza nazwą cofa potwierdzenie automatu.
    /// </summary>
    public Result<IReadOnlyList<TerminFaktury>> Zmien(DaneHarmonogramu dane, DateOnly dzis, Func<DateOnly, bool> czyWolny, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var bledy = Sprawdz(dane);
        if (dane.Rytm.Poczatek < dzis && dane.Rytm.Poczatek != Rytm.Poczatek)
        {
            bledy["dataPoczatku"] = ["Data początku nie może być wcześniejsza niż dzisiaj — harmonogram nie wystawia faktur wstecz."];
        }

        if (dane.LiczbaWystawien < Wystawiono)
        {
            bledy["liczbaWystawien"] = [$"Powstało już {Wystawiono} faktur — podaj co najmniej tyle."];
        }

        if (bledy.Count > 0)
        {
            return Niepoprawny(bledy);
        }

        var nowyRytm = dane.Rytm != Rytm;
        var istotna = nowyRytm || dane.LiczbaWystawien != LiczbaWystawien || dane.KontrahentId != KontrahentId || !dane.Tresc.TaSama(Tresc);
        List<TerminFaktury> porzucone = nowyRytm && Status != StatusHarmonogramu.Roboczy ? Zalegle(dzis, czyWolny) : [];
        Zapisz(dane, teraz);
        if (istotna)
        {
            CofnijPotwierdzenie();
        }

        if (porzucone.Count > 0)
        {
            OstatniTermin = porzucone[^1].Termin;
        }

        if (nowyRytm || NastepnyTermin is null)
        {
            UstawNastepny(OdDnia(dzis, czyWolny));
        }

        if (WyczerpanaLiczba || NastepnyTermin is null)
        {
            Zakoncz();
        }
        else if (Status == StatusHarmonogramu.Zakonczony)
        {
            Status = StatusHarmonogramu.Wstrzymany;
        }

        return Result<IReadOnlyList<TerminFaktury>>.Success(porzucone);
    }

    public Result Uruchom(DateOnly dzis, Func<DateOnly, bool> czyWolny, DateTimeOffset teraz)
    {
        if (Status != StatusHarmonogramu.Roboczy)
        {
            return BledyHarmonogramu.NieRoboczy;
        }

        UstawNastepny(OdDnia(dzis, czyWolny));
        if (NastepnyTermin is null)
        {
            return BledyHarmonogramu.BrakTerminow;
        }

        (Status, ZmienionoO) = (StatusHarmonogramu.Aktywny, teraz);
        return Result.Success();
    }

    public Result Wstrzymaj(DateTimeOffset teraz)
    {
        if (Status != StatusHarmonogramu.Aktywny)
        {
            return BledyHarmonogramu.NieAktywny;
        }

        (Status, Powod, ZmienionoO) = (StatusHarmonogramu.Wstrzymany, null, teraz);
        return Result.Success();
    }

    /// <summary>Wstrzymanie przez program: danych nie da się użyć (np. zarchiwizowany kontrahent), a błędna faktura byłaby gorsza niż jej brak.</summary>
    public void WstrzymajZPowodu(string kod, string? opis, DateTimeOffset teraz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kod);
        (Status, Powod) = (StatusHarmonogramu.Wstrzymany, NowyPowod(kod, opis, teraz));
        Raise(new HarmonogramWstrzymany(TenantId.Value, Id.Value, Powod!.Kod));
    }

    /// <summary>Przejściowe niepowodzenie: harmonogram działa dalej, termin zostaje do następnego przebiegu.</summary>
    public void OdnotujBlad(string kod, string? opis, DateTimeOffset teraz) => Powod = NowyPowod(kod, opis, teraz);

    /// <summary>
    /// Wznowienie. Terminy, które minęły w czasie wstrzymania, zostają do przygotowania jako szkice (<paramref name="zZaleglymi"/>) albo wracają w wyniku jako pominięte.
    /// </summary>
    public Result<IReadOnlyList<TerminFaktury>> Wznow(bool zZaleglymi, DateOnly dzis, Func<DateOnly, bool> czyWolny, DateTimeOffset teraz)
    {
        if (Status == StatusHarmonogramu.Zakonczony)
        {
            return BledyHarmonogramu.Zakonczony;
        }

        if (Status != StatusHarmonogramu.Wstrzymany)
        {
            return BledyHarmonogramu.NieWstrzymany;
        }

        List<TerminFaktury> pominiete = zZaleglymi ? [] : Zalegle(dzis, czyWolny);
        (Status, Powod, ZmienionoO) = (StatusHarmonogramu.Aktywny, null, teraz);
        if (pominiete.Count > 0)
        {
            (OstatniTermin, OstatniOkresOd) = (pominiete[^1].Termin, pominiete[^1].OkresOd);
            UstawNastepny(Rytm.Terminy(pominiete[^1].Termin.AddDays(1), czyWolny));
            if (NastepnyTermin is null)
            {
                Zakoncz();
            }
        }

        return Result<IReadOnlyList<TerminFaktury>>.Success(pominiete);
    }

    public Result Pomin(DateOnly termin, Func<DateOnly, bool> czyWolny, DateTimeOffset teraz)
    {
        if (Status == StatusHarmonogramu.Zakonczony)
        {
            return BledyHarmonogramu.Zakonczony;
        }

        if (_pominiete.Contains(termin))
        {
            return Result.Success();
        }

        if (_pominiete.Count >= MaksPominietych || NastepnyTermin is not { } od || termin < od || Rytm.Terminy(termin, czyWolny).FirstOrDefault()?.Termin != termin)
        {
            return BledyHarmonogramu.NieznanyTermin;
        }

        _pominiete = [.. _pominiete.Append(termin).Order()];
        ZmienionoO = teraz;
        return Result.Success();
    }

    public Result PrzywrocTermin(DateOnly termin, DateTimeOffset teraz)
    {
        if (!_pominiete.Contains(termin))
        {
            return BledyHarmonogramu.NieznanyTermin;
        }

        _pominiete = [.. _pominiete.Where(t => t != termin)];
        ZmienionoO = teraz;
        return Result.Success();
    }

    /// <summary>Włącza automat albo ponownie go potwierdza po zmianie danych.</summary>
    public Result PotwierdzAutomat(TrybHarmonogramu tryb, Guid uzytkownik, string odcisk, DateTimeOffset teraz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(odcisk);
        if (tryb is not (TrybHarmonogramu.Wystaw or TrybHarmonogramu.WystawIWyslij))
        {
            return Error.Validation("cykliczne.zly_tryb", "Wybierz tryb automatu.", new Dictionary<string, string[]> { ["tryb"] = ["Wystaw albo WystawIWyslij."] });
        }

        if (Status == StatusHarmonogramu.Zakonczony)
        {
            return BledyHarmonogramu.Zakonczony;
        }

        (Tryb, Potwierdzenie, ZmienionoO) = (tryb, new PotwierdzenieAutomatu(uzytkownik, teraz, odcisk), teraz);
        Raise(new AutomatHarmonogramuZmieniony(TenantId.Value, Id.Value, Tryb.ToString(), true));
        return Result.Success();
    }

    public Result WylaczAutomat(DateTimeOffset teraz)
    {
        if (Tryb == TrybHarmonogramu.Szkic)
        {
            return BledyHarmonogramu.NicDoPotwierdzenia;
        }

        (Tryb, Potwierdzenie, ZmienionoO) = (TrybHarmonogramu.Szkic, null, teraz);
        Raise(new AutomatHarmonogramuZmieniony(TenantId.Value, Id.Value, Tryb.ToString(), false));
        return Result.Success();
    }

    /// <summary>Automat zostaje wybrany, ale do ponownego potwierdzenia powstają szkice.</summary>
    public void CofnijPotwierdzenie()
    {
        if (Potwierdzenie is not null)
        {
            Potwierdzenie = null;
            Raise(new AutomatHarmonogramuZmieniony(TenantId.Value, Id.Value, Tryb.ToString(), false));
        }
    }

    /// <summary>Najbliższe terminy, które dadzą fakturę (bez pominiętych, z uwzględnieniem liczby faktur i daty końca).</summary>
    public IEnumerable<TerminFaktury> Nadchodzace(Func<DateOnly, bool> czyWolny) =>
        Nierozliczone(czyWolny).Where(t => !_pominiete.Contains(t.Termin)).Take(LiczbaWystawien is { } n ? Math.Max(0, n - Wystawiono) : int.MaxValue);

    /// <summary>Wszystkie nierozliczone terminy od najbliższego, także te do pominięcia.</summary>
    public IEnumerable<TerminFaktury> Nierozliczone(Func<DateOnly, bool> czyWolny) =>
        Status == StatusHarmonogramu.Zakonczony || NastepnyTermin is not { } od ? [] : Rytm.Terminy(od, czyWolny);

    public bool CzyPominiety(DateOnly termin) => _pominiete.Contains(termin);

    /// <summary>Termin załatwiony: przesuwa wskaźnik, a gdy to był ostatni — kończy harmonogram.</summary>
    public void Rozlicz(TerminFaktury termin, bool powstalaFaktura, Func<DateOnly, bool> czyWolny)
    {
        ArgumentNullException.ThrowIfNull(termin);
        if (termin.Termin != NastepnyTermin)
        {
            throw new InvalidOperationException("Terminy harmonogramu rozlicza się po kolei.");
        }

        _pominiete = [.. _pominiete.Where(t => t > termin.Termin)];
        (OstatniTermin, OstatniOkresOd) = (termin.Termin, termin.OkresOd);
        Powod = null;
        if (powstalaFaktura)
        {
            Wystawiono++;
        }

        UstawNastepny(Rytm.Terminy(termin.Termin.AddDays(1), czyWolny));
        if (WyczerpanaLiczba || NastepnyTermin is null)
        {
            Zakoncz();
        }
    }

    private bool WyczerpanaLiczba => LiczbaWystawien is { } n && Wystawiono >= n;

    /// <summary>Terminy, których dzień wystawienia już minął.</summary>
    private List<TerminFaktury> Zalegle(DateOnly dzis, Func<DateOnly, bool> czyWolny) => [.. Nierozliczone(czyWolny).TakeWhile(t => t.DataWystawienia < dzis)];

    private IEnumerable<TerminFaktury> OdDnia(DateOnly dzis, Func<DateOnly, bool> czyWolny) =>
        Rytm.Terminy(dzis.AddDays(-ZapasPrzesuniecia), czyWolny).Where(t => t.DataWystawienia >= dzis && (OstatniOkresOd is null || t.OkresOd > OstatniOkresOd) && (OstatniTermin is null || t.Termin > OstatniTermin));

    private void UstawNastepny(IEnumerable<TerminFaktury> terminy)
    {
        var t = terminy.FirstOrDefault();
        (NastepnyTermin, NastepnaData) = (t?.Termin, t?.DataWystawienia);
    }

    private void Zakoncz() => (Status, NastepnyTermin, NastepnaData) = (StatusHarmonogramu.Zakonczony, null, null);

    private void Zapisz(DaneHarmonogramu d, DateTimeOffset teraz)
    {
        Nazwa = d.Nazwa!.Trim();
        KontrahentId = d.KontrahentId;
        Rytm = d.Rytm;
        LiczbaWystawien = d.LiczbaWystawien;
        Tresc = d.Tresc;
        ZmienionoO = teraz;
    }

    private static Dictionary<string, string[]> Sprawdz(DaneHarmonogramu d)
    {
        var bledy = d.Rytm.Bledy();
        if (string.IsNullOrWhiteSpace(d.Nazwa) || d.Nazwa.Trim().Length > MaksymalnaDlugoscNazwy)
        {
            bledy["nazwa"] = [$"Nazwa jest wymagana (najwyżej {MaksymalnaDlugoscNazwy} znaków)."];
        }

        if (d.KontrahentId == Guid.Empty)
        {
            bledy["kontrahentId"] = ["Wskaż kontrahenta."];
        }

        if (d.LiczbaWystawien is < 1 or > MaksLiczbaWystawien)
        {
            bledy["liczbaWystawien"] = [$"Liczba faktur: 1–{MaksLiczbaWystawien}."];
        }
        else if (d.LiczbaWystawien is not null && d.Rytm.Koniec is not null)
        {
            bledy["liczbaWystawien"] = ["Podaj datę końca albo liczbę faktur, nie oba naraz."];
        }

        d.Tresc.Waliduj(bledy);
        return bledy;
    }

    private static PowodHarmonogramu NowyPowod(string kod, string? opis, DateTimeOffset teraz) => new(
        kod.Length > MaksymalnaDlugoscKodu ? kod[..MaksymalnaDlugoscKodu] : kod, opis?.Length > MaksymalnaDlugoscOpisu ? opis[..MaksymalnaDlugoscOpisu] : opis, teraz);

    private static Error Niepoprawny(Dictionary<string, string[]> bledy) => Error.Validation("cykliczne.niepoprawny", "Dane harmonogramu są niepoprawne.", bledy);
}
