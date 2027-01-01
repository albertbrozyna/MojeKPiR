using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SrodkiTrwale;

public readonly record struct SrodekTrwalyId(Guid Value) : IStronglyTypedId;

[EventContract("fixed_assets.asset_accepted", 1)]
public sealed record SrodekTrwalyPrzyjety(Guid TenantId, Guid SrodekId) : IDomainEvent;

[EventContract("fixed_assets.depreciation_posted", 1)]
public sealed record OdpisAmortyzacyjnyNaliczony(Guid TenantId, Guid SrodekId, int Rok, int Miesiac, decimal Kwota, Guid WpisKpirId) : IDomainEvent;

[EventContract("fixed_assets.asset_disposed", 1)]
public sealed record SrodekTrwalyZbyty(Guid TenantId, Guid SrodekId, DateOnly Data, bool Sprzedaz, decimal WartoscNetto) : IDomainEvent;

public enum StatusSrodkaTrwalego
{
    Aktywny = 1,
    Zamortyzowany = 2,
    Zlikwidowany = 3,
    Sprzedany = 4,
}

/// <summary>Sposób nabycia (rodzaj dokumentu stwierdzającego nabycie) — kody wykazywane w JPK_ST są w regule <c>st.jpk</c>.</summary>
public enum SposobNabyciaSrodka
{
    UmowaSprzedazy = 1,
    Darowizna = 2,
    WkladNiepieniezny = 3,
    Wytworzenie = 4,
    FakturaVat = 5,
    Inny = 6,
}

/// <summary>Przyczyna wykreślenia z ewidencji; sprzedany środek ma zawsze <see cref="Sprzedaz"/>, zlikwidowany — jedną z pozostałych.</summary>
public enum PrzyczynaWykresleniaSrodka
{
    Sprzedaz = 1,
    Niedobor = 2,
    Kradziez = 3,
    Darowizna = 4,
    WkladNiepieniezny = 5,
    Inna = 6,
}

/// <summary>Zwiększenie wartości początkowej (ulepszenie, art. 22g ust. 17) — dopisywane, nigdy zmieniane.</summary>
public sealed record ZmianaWartosciSrodka(int Lp, DateOnly Data, decimal Kwota, string Opis);

/// <summary>
/// Odpis zaksięgowany za okres kończący się w miesiącu <see cref="Rok"/>/<see cref="Miesiac"/>; <see cref="WpisKpirId"/> — zapis zbiorczy księgi.
/// <see cref="Koszt"/> — część będąca kosztem podatkowym, gdy ogranicza ją przepis (np. limit wartości samochodu); <c>null</c> — cały odpis.
/// </summary>
public sealed record OdpisAmortyzacyjny(int Rok, int Miesiac, decimal Kwota, Guid? WpisKpirId, decimal? Koszt = null)
{
    public decimal KosztPodatkowy => Koszt ?? Kwota;

    public MiesiacAmortyzacji Okres => new(Rok, Miesiac);
}

/// <summary>Dane karty środka trwałego / WNiP podawane przy przyjęciu i zmianie (przed pierwszym odpisem).</summary>
public sealed record DaneSrodkaTrwalego(
    RodzajSrodkaTrwalego Rodzaj,
    string? NumerInwentarzowy,
    string? Nazwa,
    string? SymbolKst,
    DateOnly DataNabycia,
    DateOnly DataPrzyjecia,
    DateOnly DataWprowadzenia,
    decimal WartoscPoczatkowa,
    string? DowodNabycia,
    string? Metoda,
    string? Wariant = null,
    decimal? StawkaWykazuProc = null,
    decimal? Wspolczynnik = null,
    decimal? StawkaProc = null,
    OkresOdpisow OkresOdpisow = OkresOdpisow.Miesieczny,
    DateOnly? MiesiacOdpisuJednorazowego = null,
    IReadOnlyList<string>? Oswiadczenia = null,
    string? Uwagi = null,
    SposobNabyciaSrodka? SposobNabycia = null,
    DateOnly? OtwarcieDo = null,
    decimal? OtwarcieUmorzenie = null,
    decimal? OtwarcieWTymRoku = null,
    decimal? OtwarcieKoszt = null);

/// <summary>Kontekst walidacji z danych reguł obowiązujących w dniu wprowadzenia do ewidencji.</summary>
public sealed record KontekstAmortyzacji(
    IReadOnlyList<MetodaAmortyzacji> Metody,
    IReadOnlyList<PozycjaWykazuStawek> Wykaz,
    Func<string, bool> IstniejeKst,
    decimal? LimitRoczny = null,
    decimal WykorzystanyLimit = 0m);

/// <summary>
/// Karta ewidencji środków trwałych oraz WNiP (art. 22n ust. 1 i 2, ADR-072): parametry amortyzacji z danych reguł (metody, Wykaz stawek, limity),
/// plan wyliczany deterministycznie (<see cref="AlgorytmyAmortyzacji"/>), odpisy i zwiększenia tylko dopisywane (append-only). Parametry karty
/// można zmienić wyłącznie przed pierwszym odpisem (art. 22h ust. 2 — metoda do pełnego zamortyzowania).
/// </summary>
public sealed partial class SrodekTrwaly : AggregateRoot<SrodekTrwalyId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNumeru = 32;
    public const int MaksymalnaDlugoscNazwy = 200;
    public const int MaksymalnaDlugoscDowodu = 200;
    public const int MaksymalnaDlugoscUwag = 1000;
    public const int MaksymalnaDlugoscNumeruKsef = 64;
    public const decimal MaksymalnaKwota = 999_999_999_999.99m;
    public const decimal MaksymalnyWspolczynnik = 10m;

    private List<ZmianaWartosciSrodka> _zmiany = [];
    private List<OdpisAmortyzacyjny> _odpisy = [];
    private List<string> _oswiadczenia = [];
    private IReadOnlyCollection<UlgaFirmy> _zawieszenia = [];

    private SrodekTrwaly()
        : base(new SrodekTrwalyId(Guid.AllBitsSet))
    {
    }

    private SrodekTrwaly(SrodekTrwalyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public RodzajSrodkaTrwalego Rodzaj { get; private set; }

    public string NumerInwentarzowy { get; private set; } = string.Empty;

    public string Nazwa { get; private set; } = string.Empty;

    public string? SymbolKst { get; private set; }

    public DateOnly DataNabycia { get; private set; }

    public DateOnly DataPrzyjecia { get; private set; }

    public DateOnly DataWprowadzenia { get; private set; }

    public decimal WartoscPoczatkowa { get; private set; }

    public string? DowodNabycia { get; private set; }

    public string Metoda { get; private set; } = string.Empty;

    public AlgorytmAmortyzacji Algorytm { get; private set; }

    public string? Wariant { get; private set; }

    public decimal StawkaWykazuProc { get; private set; }

    public decimal Wspolczynnik { get; private set; } = 1m;

    /// <summary>Roczna stawka stosowana (stawka z Wykazu × współczynnik, stawka indywidualna albo 100 dla jednorazowej).</summary>
    public decimal StawkaProc { get; private set; }

    public OkresOdpisow OkresOdpisow { get; private set; }

    /// <summary>Pierwszy miesiąc odpisów: miesiąc po wprowadzeniu do ewidencji (art. 22h ust. 1 pkt 1) albo wybrany miesiąc odpisu jednorazowego.</summary>
    public DateOnly PierwszyOdpis { get; private set; }

    public IReadOnlyList<string> Oswiadczenia => _oswiadczenia;

    public string? Uwagi { get; private set; }

    public StatusSrodkaTrwalego Status { get; private set; }

    public DateOnly? DataZbycia { get; private set; }

    public string? OpisZbycia { get; private set; }

    /// <summary><c>null</c> — nie podano (karty sprzed etapu 10c).</summary>
    public SposobNabyciaSrodka? SposobNabycia { get; private set; }

    public PrzyczynaWykresleniaSrodka? PrzyczynaWykreslenia { get; private set; }

    /// <summary>Numer KSeF faktury zbycia, jeśli zbycie dokumentuje e-faktura.</summary>
    public string? NumerKsefZbycia { get; private set; }

    /// <summary>Niezamortyzowana wartość ujęta w kosztach po zbyciu; <c>null</c> — jeszcze nie ujęta.</summary>
    public decimal? KosztZbycia { get; private set; }

    public Guid? WpisKpirZbyciaId { get; private set; }

    /// <summary>Ostatni miesiąc odpisów sprzed przejścia na program (pierwszy dzień miesiąca); <c>null</c> — środek amortyzowany w programie od początku.</summary>
    public DateOnly? OtwarcieDo { get; private set; }

    public decimal OtwarcieUmorzenie { get; private set; }

    public decimal OtwarcieWTymRoku { get; private set; }

    public decimal OtwarcieKoszt { get; private set; }

    public StanOtwarciaSrodka? Otwarcie => OtwarcieDo is { } d ? new(MiesiacAmortyzacji.Z(d), OtwarcieUmorzenie, OtwarcieWTymRoku, OtwarcieKoszt) : null;

    public IReadOnlyList<ZmianaWartosciSrodka> Zmiany => _zmiany;

    public IReadOnlyList<OdpisAmortyzacyjny> Odpisy => _odpisy;

    public DateTimeOffset UtworzonoO { get; private set; }

    public decimal Wartosc => WartoscPoczatkowa + _zmiany.Sum(z => z.Kwota);

    public decimal Umorzenie => OtwarcieUmorzenie + _odpisy.Sum(o => o.Kwota);

    public decimal WartoscNetto => Wartosc - Umorzenie;

    /// <summary>Suma odpisów do miesiąca włącznie, razem ze stanem otwarcia.</summary>
    public decimal UmorzenieNa(MiesiacAmortyzacji m) => (Otwarcie is { } o && o.Do <= m ? o.Umorzenie : 0m) + _odpisy.Where(x => x.Okres <= m).Sum(x => x.Kwota);

    /// <summary>Odpisy roku do miesiąca włącznie (kwota i koszt podatkowy), razem z częścią stanu otwarcia z tego roku.</summary>
    public (decimal Kwota, decimal Koszt) OdpisyRoku(int rok, MiesiacAmortyzacji m)
    {
        var odpisy = _odpisy.Where(o => o.Rok == rok && o.Okres <= m).ToList();
        var (kwota, koszt) = Otwarcie is { WTymRoku: > 0m } s && s.Do.Rok == rok && s.Do <= m
            ? (s.WTymRoku, AlgorytmyAmortyzacji.Grosze(s.WTymRoku * s.Koszt / s.Umorzenie))
            : (0m, 0m);
        return (kwota + odpisy.Sum(o => o.Kwota), koszt + odpisy.Sum(o => o.KosztPodatkowy));
    }

    private bool MaOdpisPo(DateOnly data) => _odpisy.Any(o => o.Okres > MiesiacAmortyzacji.Z(data)) || Otwarcie?.Do > MiesiacAmortyzacji.Z(data);

    public bool Zbyty => Status is StatusSrodkaTrwalego.Zlikwidowany or StatusSrodkaTrwalego.Sprzedany;

    public static Result<SrodekTrwaly> Przyjmij(SrodekTrwalyId id, TenantId tenantId, DaneSrodkaTrwalego dane, KontekstAmortyzacji kontekst, DateTimeOffset teraz)
    {
        var srodek = new SrodekTrwaly(id) { TenantId = tenantId, Status = StatusSrodkaTrwalego.Aktywny, UtworzonoO = teraz };
        var wynik = srodek.Ustaw(dane, kontekst);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        srodek.Raise(new SrodekTrwalyPrzyjety(tenantId.Value, id.Value));
        return srodek;
    }

    public Result Zmien(DaneSrodkaTrwalego dane, KontekstAmortyzacji kontekst) =>
        _odpisy.Count > 0 || Zbyty || _zmiany.Count > 0
            ? Error.BusinessRule("st.po_pierwszym_odpisie", "Kartę można zmienić tylko przed pierwszym odpisem i zwiększeniem wartości (art. 22h ust. 2) — korekty przez nowe operacje.")
            : Ustaw(dane, kontekst);

    public Result MoznaUsunac() => _odpisy.Count > 0 || _zmiany.Count > 0
        ? Error.BusinessRule("st.ma_odpisy", "Środka z odpisami lub zwiększeniami nie można usunąć — zlikwiduj go albo zbądź.")
        : Result.Success();

    /// <summary>Plan amortyzacji karty (miesięcznie), z uwzględnieniem zwiększeń i zbycia.</summary>
    public IReadOnlyList<PozycjaPlanuAmortyzacji> Plan() => AlgorytmyAmortyzacji.Dla(Algorytm).Plan(new ParametryPlanu(
        Algorytm, WartoscPoczatkowa, StawkaProc, StawkaWykazuProc, MiesiacAmortyzacji.Z(PierwszyOdpis), DataZbycia is { } z ? MiesiacAmortyzacji.Z(z) : null,
        [.. _zmiany.Select(z => (MiesiacAmortyzacji.Z(z.Data).Nastepny(), z.Kwota))], Otwarcie, Przerwa));

    /// <summary>Okresy zawieszenia działalności firmy — nie należą do karty, podaje je repozytorium przy wczytaniu.</summary>
    public void UwzglednijZawieszenia(IReadOnlyCollection<UlgaFirmy> okresy) => _zawieszenia = okresy;

    /// <summary>
    /// Art. 22c pkt 5: bez amortyzacji od miesiąca po miesiącu zawieszenia, do ostatniego miesiąca zawieszonego w całości. Miesiąca z zaksięgowanym odpisem
    /// przerwa nie dotyczy, bo odpisy są niezmienialne.
    /// </summary>
    private bool Przerwa(MiesiacAmortyzacji m) =>
        _zawieszenia.Count > 0
        && ZawieszenieDzialalnosci.CalyOkres(_zawieszenia, new DateOnly(m.Rok, m.Miesiac, 1).AddDays(-1), m.Ostatni)
        && Ksiegowanie(m) is var k && _odpisy.All(o => o.Okres != k);

    /// <summary>Miesiąc księgowania odpisu za miesiąc planu: koniec okresu (kwartał/rok — art. 22h ust. 4) albo miesiąc zbycia, jeśli wcześniejszy.</summary>
    public MiesiacAmortyzacji Ksiegowanie(MiesiacAmortyzacji m)
    {
        var koniec = Algorytm == AlgorytmAmortyzacji.Jednorazowy ? m : OkresOdpisow switch
        {
            OkresOdpisow.Kwartalny => new MiesiacAmortyzacji(m.Rok, ((m.Miesiac - 1) / 3 * 3) + 3),
            OkresOdpisow.Roczny => new MiesiacAmortyzacji(m.Rok, 12),
            _ => m,
        };
        return DataZbycia is { } z && MiesiacAmortyzacji.Z(z) < koniec ? MiesiacAmortyzacji.Z(z) : koniec;
    }

    /// <summary>
    /// Kwota odpisu do zaksięgowania w miesiącu <paramref name="m"/> (suma miesięcy planu księgowanych w tym miesiącu); <c>null</c>, gdy w tym miesiącu nic
    /// nie przypada albo odpis jest już zaksięgowany. Błąd, gdy odpis przypada, a wcześniejszy odpis nie został zaksięgowany (odpisy kolejno, bez przenoszenia kosztów).
    /// </summary>
    public Result<decimal?> DoZaksiegowania(MiesiacAmortyzacji m)
    {
        if (_odpisy.Any(o => o.Okres == m))
        {
            return (decimal?)null;
        }

        var grupy = Plan().GroupBy(p => Ksiegowanie(new MiesiacAmortyzacji(p.Rok, p.Miesiac))).ToList();
        var kwota = grupy.FirstOrDefault(g => g.Key == m)?.Sum(p => p.Kwota);
        if (kwota is not > 0)
        {
            return (decimal?)null;
        }

        var zalegly = grupy.Select(g => g.Key).Where(k => k < m && _odpisy.All(o => o.Okres != k)).Order().FirstOrDefault();
        if (zalegly != default)
        {
            return Error.BusinessRule("st.zalegly_odpis", $"Najpierw nalicz odpis za {zalegly.Miesiac:00}/{zalegly.Rok}.")
                .WithArgs(("rok", zalegly.Rok), ("miesiac", zalegly.Miesiac));
        }

        return kwota;
    }

    /// <summary><paramref name="koszt"/> — część odpisu będąca kosztem podatkowym (<c>null</c> — cały odpis); umorzenie rośnie o pełną kwotę.</summary>
    public Result DodajOdpis(MiesiacAmortyzacji m, decimal kwota, Guid wpisKpirId, decimal? koszt = null)
    {
        if (kwota <= 0 || kwota > WartoscNetto)
        {
            return Error.BusinessRule("st.odpis_ponad_wartosc", "Suma odpisów nie może przekroczyć wartości początkowej (art. 22h ust. 1 pkt 1).");
        }

        if (_odpisy.Any(o => o.Okres == m))
        {
            return Error.Conflict("st.odpis_istnieje", "Odpis za ten miesiąc jest już naliczony.");
        }

        if (koszt < 0 || koszt > kwota)
        {
            return Error.BusinessRule("st.koszt_ponad_odpis", "Koszt podatkowy nie może przekroczyć odpisu.");
        }

        _odpisy = [.. _odpisy, new OdpisAmortyzacyjny(m.Rok, m.Miesiac, kwota, wpisKpirId, koszt == kwota ? null : koszt)];
        if (WartoscNetto == 0m && !Zbyty)
        {
            Status = StatusSrodkaTrwalego.Zamortyzowany;
        }

        Raise(new OdpisAmortyzacyjnyNaliczony(TenantId.Value, Id.Value, m.Rok, m.Miesiac, kwota, wpisKpirId));
        return Result.Success();
    }

    /// <summary>Ponowne powiązanie odpisu z nowym zapisem księgi, gdy poprzedni zapis usunięto z bufora (kwota odpisu bez zmian).</summary>
    public void PowiazOdpis(MiesiacAmortyzacji m, Guid wpisKpirId) =>
        _odpisy = [.. _odpisy.Select(o => o.Okres == m ? o with { WpisKpirId = wpisKpirId } : o)];

    public Result ZwiekszWartosc(DateOnly data, decimal kwota, string? opis)
    {
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var tekst = opis?.Trim();
        if (string.IsNullOrEmpty(tekst) || tekst.Length > MaksymalnaDlugoscDowodu)
        {
            bledy["opis"] = [$"Opis zwiększenia (dowód): 1–{MaksymalnaDlugoscDowodu} znaków."];
        }

        if (!Kwota(kwota))
        {
            bledy["kwota"] = ["Kwota zwiększenia: dodatnia, w złotych i groszach."];
        }

        if (data < DataWprowadzenia)
        {
            bledy["data"] = ["Zwiększenie nie może poprzedzać wprowadzenia do ewidencji."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("st.zwiekszenie_niepoprawne", "Zwiększenie wartości jest niepoprawne.", bledy);
        }

        if (Zbyty)
        {
            return Error.BusinessRule("st.zbyty", "Środek jest zlikwidowany lub sprzedany.");
        }

        if (Algorytm == AlgorytmAmortyzacji.Jednorazowy)
        {
            return Error.BusinessRule("st.zwiekszenie_jednorazowa", "Zwiększenie wartości środka amortyzowanego jednorazowo nie jest obsługiwane (BACKLOG O-10a-4).");
        }

        if (MaOdpisPo(data))
        {
            return Error.BusinessRule("st.zwiekszenie_po_odpisach", "Po miesiącu zwiększenia są już zaksięgowane odpisy — odpisy są niezmienialne.");
        }

        _zmiany = [.. _zmiany, new ZmianaWartosciSrodka(_zmiany.Count + 1, data, kwota, tekst!)];
        Status = StatusSrodkaTrwalego.Aktywny;
        return Result.Success();
    }

    /// <summary>Likwidacja albo sprzedaż: odpisy kończą się w miesiącu zbycia (art. 22h ust. 1 pkt 1); po nim brak odpisów.</summary>
    public Result Zbyj(DateOnly data, bool sprzedaz, string? opis, PrzyczynaWykresleniaSrodka? przyczyna = null, string? numerKsef = null)
    {
        var tekst = opis?.Trim();
        if (string.IsNullOrEmpty(tekst) || tekst.Length > MaksymalnaDlugoscDowodu)
        {
            return Error.Validation("st.zbycie_niepoprawne", "Zbycie jest niepoprawne.", new Dictionary<string, string[]> { ["opis"] = [$"Opis (dowód, przyczyna): 1–{MaksymalnaDlugoscDowodu} znaków."] });
        }

        if (Zbyty)
        {
            return Error.BusinessRule("st.zbyty", "Środek jest zlikwidowany lub sprzedany.");
        }

        if (data < DataWprowadzenia || MaOdpisPo(data))
        {
            return Error.BusinessRule("st.zbycie_przed_odpisami", "Data zbycia nie może poprzedzać wprowadzenia ani miesięcy z zaksięgowanymi odpisami.");
        }

        var dane = SprawdzWykreslenie(sprzedaz, przyczyna, numerKsef);
        if (dane.IsFailure)
        {
            return dane;
        }

        DataZbycia = data;
        OpisZbycia = tekst;
        PrzyczynaWykreslenia = sprzedaz ? PrzyczynaWykresleniaSrodka.Sprzedaz : przyczyna;
        NumerKsefZbycia = Pusty(numerKsef);
        Status = sprzedaz ? StatusSrodkaTrwalego.Sprzedany : StatusSrodkaTrwalego.Zlikwidowany;
        Raise(new SrodekTrwalyZbyty(TenantId.Value, Id.Value, data, sprzedaz, WartoscNetto));
        return Result.Success();
    }

    /// <summary>
    /// Koszt podatkowy przy zbyciu. Sprzedaż (art. 24 ust. 2 i 2a ustawy o PIT): wartość początkowa minus suma odpisów, a dla samochodu osobowego wartość do
    /// <paramref name="limitWartosci"/> minus odpisy zaliczone do kosztów. Likwidacja, niedobór i kradzież: strata w części niepokrytej odpisami (art. 23 ust. 1 pkt 5),
    /// gdy użytkownik potwierdzi warunki z pkt 6 i 48. Darowizna i wkład niepieniężny mają inne zasady — nie liczymy ich tutaj.
    /// </summary>
    public Result<decimal> KosztPrzyZbyciu(decimal? limitWartosci, bool potwierdzoneWarunki)
    {
        if (!Zbyty)
        {
            return Error.BusinessRule("st.nie_zbyty", "Środek nie jest sprzedany ani zlikwidowany.");
        }

        var sprzedaz = Status == StatusSrodkaTrwalego.Sprzedany;
        if (!sprzedaz && PrzyczynaWykreslenia is PrzyczynaWykresleniaSrodka.Darowizna or PrzyczynaWykresleniaSrodka.WkladNiepieniezny)
        {
            return Error.BusinessRule("st.zbycie_bez_kosztu", "Przy darowiźnie i wkładzie niepieniężnym program nie ujmuje niezamortyzowanej wartości w kosztach.");
        }

        var zalegly = Plan().Select(p => Ksiegowanie(new MiesiacAmortyzacji(p.Rok, p.Miesiac))).Where(k => _odpisy.All(o => o.Okres != k)).Order().FirstOrDefault();
        if (zalegly != default)
        {
            return Error.BusinessRule("st.zalegly_odpis", $"Najpierw nalicz odpis za {zalegly.Miesiac:00}/{zalegly.Rok}.").WithArgs(("rok", zalegly.Rok), ("miesiac", zalegly.Miesiac));
        }

        var limit = limitWartosci < Wartosc ? limitWartosci : null;
        if (!sprzedaz && limit is not null)
        {
            return Error.BusinessRule("st.strata_auta_ponad_limit", "Strata w samochodzie droższym niż limit wymaga oceny księgowej — wpisz ją do księgi ręcznie.");
        }

        if (!sprzedaz && !potwierdzoneWarunki)
        {
            return Error.BusinessRule("st.potwierdz_warunki_straty", "Potwierdź, że strata jest kosztem: środek nie stracił przydatności przez zmianę rodzaju działalności, a samochód miał dobrowolne ubezpieczenie.");
        }

        var koszt = limit is { } l ? Math.Max(0m, l - OtwarcieKoszt - _odpisy.Sum(o => o.KosztPodatkowy)) : WartoscNetto;
        return koszt > 0m ? koszt : Error.BusinessRule("st.zbycie_zamortyzowany", "Nie ma już wartości, którą można ująć w kosztach.");
    }

    public void PowiazKosztZbycia(decimal koszt, Guid wpisKpirId) => (KosztZbycia, WpisKpirZbyciaId) = (koszt, wpisKpirId);

    /// <summary>
    /// Dane opisowe ewidencji (JPK_ST), które można uzupełnić także po pierwszym odpisie — nie wpływają na wysokość odpisów.
    /// Przyczyna i numer KSeF dotyczą tylko środka wykreślonego.
    /// </summary>
    public Result UzupelnijDaneEwidencji(SposobNabyciaSrodka? sposobNabycia, PrzyczynaWykresleniaSrodka? przyczyna, string? numerKsefZbycia)
    {
        if (!Zbyty && (przyczyna is not null || Pusty(numerKsefZbycia) is not null))
        {
            return Error.Validation("st.dane_ewidencji", "Dane ewidencji są niepoprawne.", new Dictionary<string, string[]>
            {
                [przyczyna is null ? "numerKsef" : "przyczyna"] = ["Podaj dopiero po wykreśleniu środka z ewidencji."],
            });
        }

        var dane = Zbyty ? SprawdzWykreslenie(Status == StatusSrodkaTrwalego.Sprzedany, przyczyna, numerKsefZbycia) : Result.Success();
        if (dane.IsFailure)
        {
            return dane;
        }

        SposobNabycia = sposobNabycia;
        PrzyczynaWykreslenia = Status == StatusSrodkaTrwalego.Sprzedany ? PrzyczynaWykresleniaSrodka.Sprzedaz : przyczyna;
        NumerKsefZbycia = Pusty(numerKsefZbycia);
        return Result.Success();
    }

    private static string? Pusty(string? tekst) => string.IsNullOrWhiteSpace(tekst) ? null : tekst.Trim();

    private static Result SprawdzWykreslenie(bool sprzedaz, PrzyczynaWykresleniaSrodka? przyczyna, string? numerKsef)
    {
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (przyczyna is { } p && (p == PrzyczynaWykresleniaSrodka.Sprzedaz) != sprzedaz)
        {
            bledy["przyczyna"] = [sprzedaz ? "Przyczyną wykreślenia sprzedanego środka jest sprzedaż." : "Sprzedaż oznacz operacją „Sprzedaż”."];
        }

        if (Pusty(numerKsef) is { } numer && !WzorNumeruKsef().IsMatch(numer))
        {
            bledy["numerKsef"] = ["Numer KSeF ma niepoprawną postać (NIP-RRRRMMDD-xxxxxx-xxxxxx-xx)."];
        }

        return bledy.Count > 0 ? Error.Validation("st.dane_ewidencji", "Dane ewidencji są niepoprawne.", bledy) : Result.Success();
    }

    /// <summary>Wzorzec typu TNumerKSeF ze schematu JPK_ST (1).</summary>
    [System.Text.RegularExpressions.GeneratedRegex(
        @"^([1-9](([0-9][1-9])|([1-9][0-9]))[0-9]{7}|M[0-9]{9}|[A-Z]{3}[0-9]{7})-(20[2-9][0-9]|2[1-9][0-9]{2}|[3-9][0-9]{3})(0[1-9]|1[0-2])(0[1-9]|[1-2][0-9]|3[0-1])-([0-9A-F]{6})-?([0-9A-F]{6})-([0-9A-F]{2})\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex WzorNumeruKsef();

    private static bool Kwota(decimal kwota) => kwota > 0 && kwota <= MaksymalnaKwota && decimal.Round(kwota, 2) == kwota;

    private static bool Tekst(string? tekst, int maks) => !string.IsNullOrEmpty(tekst) && tekst.Length <= maks && !tekst.Any(char.IsControl);

    private Result Ustaw(DaneSrodkaTrwalego d, KontekstAmortyzacji k)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(k);
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Blad(string pole, string komunikat) => bledy[pole] = bledy.TryGetValue(pole, out var b) ? [.. b, komunikat] : [komunikat];

        var numer = d.NumerInwentarzowy?.Trim();
        if (!Tekst(numer, MaksymalnaDlugoscNumeru))
        {
            Blad("numerInwentarzowy", $"Numer inwentarzowy: 1–{MaksymalnaDlugoscNumeru} znaków.");
        }

        var nazwa = d.Nazwa?.Trim();
        if (!Tekst(nazwa, MaksymalnaDlugoscNazwy))
        {
            Blad("nazwa", $"Nazwa: 1–{MaksymalnaDlugoscNazwy} znaków.");
        }

        var dowod = string.IsNullOrWhiteSpace(d.DowodNabycia) ? null : d.DowodNabycia.Trim();
        if (dowod is { Length: > MaksymalnaDlugoscDowodu })
        {
            Blad("dowodNabycia", $"Dowód nabycia: najwyżej {MaksymalnaDlugoscDowodu} znaków.");
        }

        var uwagi = string.IsNullOrWhiteSpace(d.Uwagi) ? null : d.Uwagi.Trim();
        if (uwagi is { Length: > MaksymalnaDlugoscUwag })
        {
            Blad("uwagi", $"Uwagi: najwyżej {MaksymalnaDlugoscUwag} znaków.");
        }

        var symbol = string.IsNullOrWhiteSpace(d.SymbolKst) ? null : d.SymbolKst.Trim();
        if (d.Rodzaj == RodzajSrodkaTrwalego.SrodekTrwaly && (symbol is null || !k.IstniejeKst(symbol)))
        {
            Blad("symbolKst", "Symbol KŚT spoza Klasyfikacji Środków Trwałych.");
        }
        else if (d.Rodzaj == RodzajSrodkaTrwalego.Wnip && symbol is not null)
        {
            Blad("symbolKst", "Wartości niematerialne i prawne nie mają symbolu KŚT.");
        }

        if (d.DataPrzyjecia < d.DataNabycia)
        {
            Blad("dataPrzyjecia", "Data przyjęcia do używania nie może poprzedzać nabycia.");
        }

        if (MiesiacAmortyzacji.Z(d.DataWprowadzenia) < MiesiacAmortyzacji.Z(d.DataPrzyjecia))
        {
            Blad("dataWprowadzenia", "Wprowadzenie do ewidencji nie może poprzedzać miesiąca przyjęcia do używania.");
        }

        if (!Kwota(d.WartoscPoczatkowa))
        {
            Blad("wartoscPoczatkowa", "Wartość początkowa: dodatnia, w złotych i groszach.");
        }

        var metoda = k.Metody.FirstOrDefault(m => m.Kod == d.Metoda?.Trim());
        decimal stawka = 0m, stawkaWykazu = 0m, wspolczynnik = 1m;
        WariantMetodyAmortyzacji? wariant = null;
        var pierwszy = new DateOnly(d.DataWprowadzenia.Year, d.DataWprowadzenia.Month, 1).AddMonths(1);
        var oswiadczenia = (d.Oswiadczenia ?? []).Select(o => o.Trim()).Where(o => o.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (metoda is null)
        {
            Blad("metoda", "Metoda amortyzacji spoza reguł (art. 22h–22m).");
        }
        else
        {
            if (!metoda.Rodzaje.Contains(d.Rodzaj) || (d.Rodzaj == RodzajSrodkaTrwalego.SrodekTrwaly && symbol is not null && !metoda.Obejmuje(symbol)))
            {
                Blad("metoda", "Metoda niedostępna dla tego rodzaju lub grupy KŚT.");
            }

            if ((metoda.MinWartosc is { } min && d.WartoscPoczatkowa < min) || (metoda.MaksWartosc is { } maks && d.WartoscPoczatkowa > maks))
            {
                Blad("wartoscPoczatkowa", "Wartość początkowa poza progami metody.");
            }

            foreach (var brak in (metoda.WymaganeOswiadczenia ?? []).Where(o => !oswiadczenia.Contains(o)))
            {
                Blad("oswiadczenia", $"Wymagane oświadczenie: {brak}.");
            }

            if (metoda.Warianty is { Count: > 0 } warianty)
            {
                wariant = warianty.FirstOrDefault(w => w.Kod == d.Wariant?.Trim());
                if (wariant is null
                    || (wariant.GrupyKst is { Count: > 0 } g && (symbol is null || !g.Any(symbol.StartsWith)))
                    || (wariant.WartoscOd is { } od && d.WartoscPoczatkowa <= od)
                    || (wariant.WartoscDo is { } doW && d.WartoscPoczatkowa > doW))
                {
                    Blad("wariant", "Wariant metody nie pasuje do środka (grupa KŚT, wartość).");
                }
                else if (wariant.StalaStawkaProc is { } stala)
                {
                    stawka = stala;
                }
                else if (d.StawkaProc is not { } s || s <= 0 || s > 100 || decimal.Round(s, 2) != s
                    || (wariant.MinMiesiecy is { } minM && s * minM > 1200m))
                {
                    Blad("stawkaProc", $"Stawka indywidualna: dodatnia, najwyżej {(wariant.MinMiesiecy is { } mm ? Math.Round(1200m / mm, 2, MidpointRounding.ToZero) : 100m)}% (okres minimalny wariantu).");
                }
                else
                {
                    stawka = s;
                }
            }
            else if (metoda.Algorytm == AlgorytmAmortyzacji.Jednorazowy)
            {
                stawka = 100m;
                var przyjecie = new DateOnly(d.DataPrzyjecia.Year, d.DataPrzyjecia.Month, 1);
                var wprowadzenie = new DateOnly(d.DataWprowadzenia.Year, d.DataWprowadzenia.Month, 1);
                var (od, doM) = metoda.MiesiacOdpisu == MiesiacOdpisuJednorazowego.PrzyjecieLubNastepny
                    ? (przyjecie, przyjecie.AddMonths(1))
                    : (wprowadzenie, new DateOnly(wprowadzenie.Year, 12, 1));
                pierwszy = d.MiesiacOdpisuJednorazowego is { } wybrany ? new DateOnly(wybrany.Year, wybrany.Month, 1) : od;
                if (pierwszy < od || pierwszy > doM || pierwszy < wprowadzenie)
                {
                    Blad("miesiacOdpisuJednorazowego", $"Miesiąc odpisu jednorazowego: od {od:yyyy-MM} do {doM:yyyy-MM}, nie wcześniej niż wprowadzenie.");
                }

                if (metoda.LimitRoczny)
                {
                    if (k.LimitRoczny is not { } limit)
                    {
                        Blad("metoda", "Brak reguły limitu odpisów jednorazowych na ten rok.");
                    }
                    else if (k.WykorzystanyLimit + d.WartoscPoczatkowa > limit)
                    {
                        Blad("wartoscPoczatkowa", $"Przekroczony roczny limit odpisów jednorazowych ({limit:0.00} zł, wykorzystano {k.WykorzystanyLimit:0.00} zł).");
                    }
                }
            }

            if (metoda.StawkaZWykazu)
            {
                var kandydaci = PozycjaWykazuStawek.Dla(k.Wykaz, symbol);
                wspolczynnik = d.Wspolczynnik ?? 1m;
                if (d.StawkaWykazuProc is not { } sw || kandydaci.All(p => p.Stawka != sw))
                {
                    Blad("stawkaWykazuProc", kandydaci.Count == 0
                        ? "Brak stawki w Wykazie stawek amortyzacyjnych dla tego symbolu KŚT."
                        : $"Stawka z Wykazu dla symbolu KŚT: {string.Join(", ", kandydaci.Select(p => p.Stawka).Distinct())}%.");
                }
                else
                {
                    stawkaWykazu = sw;
                }

                if (wspolczynnik <= 0 || wspolczynnik > metoda.MaksWspolczynnik || decimal.Round(wspolczynnik, 2) != wspolczynnik)
                {
                    Blad("wspolczynnik", $"Współczynnik: większy od 0, najwyżej {metoda.MaksWspolczynnik} (art. 22i ust. 2 i 5, art. 22k ust. 1).");
                }

                stawka = stawkaWykazu * wspolczynnik;
                if (stawka > 100m)
                {
                    Blad("wspolczynnik", "Stawka po zastosowaniu współczynnika przekracza 100%.");
                }
            }
            else if (metoda.Algorytm != AlgorytmAmortyzacji.Jednorazowy)
            {
                stawkaWykazu = stawka;
            }
        }

        SprawdzOtwarcie(d, pierwszy, metoda, Blad);
        if (bledy.Count > 0)
        {
            return Error.Validation("st.karta_niepoprawna", "Karta środka trwałego jest niezgodna z art. 22a–22o ustawy o PIT.", bledy);
        }

        Rodzaj = d.Rodzaj;
        NumerInwentarzowy = numer!;
        Nazwa = nazwa!;
        SymbolKst = symbol;
        DataNabycia = d.DataNabycia;
        DataPrzyjecia = d.DataPrzyjecia;
        DataWprowadzenia = d.DataWprowadzenia;
        WartoscPoczatkowa = d.WartoscPoczatkowa;
        DowodNabycia = dowod;
        Metoda = metoda!.Kod;
        Algorytm = metoda.Algorytm;
        Wariant = wariant?.Kod;
        StawkaWykazuProc = stawkaWykazu;
        Wspolczynnik = wspolczynnik;
        StawkaProc = stawka;
        OkresOdpisow = metoda.Algorytm == AlgorytmAmortyzacji.Jednorazowy ? OkresOdpisow.Miesieczny : d.OkresOdpisow;
        PierwszyOdpis = pierwszy;
        _oswiadczenia = oswiadczenia;
        Uwagi = uwagi;
        SposobNabycia = d.SposobNabycia;
        OtwarcieDo = d.OtwarcieDo is { } o ? new DateOnly(o.Year, o.Month, 1) : null;
        OtwarcieUmorzenie = d.OtwarcieUmorzenie ?? 0m;
        OtwarcieWTymRoku = d.OtwarcieWTymRoku ?? 0m;
        OtwarcieKoszt = d.OtwarcieKoszt ?? OtwarcieUmorzenie;
        Status = WartoscNetto == 0m ? StatusSrodkaTrwalego.Zamortyzowany : StatusSrodkaTrwalego.Aktywny;
        return Result.Success();
    }

    private static void SprawdzOtwarcie(DaneSrodkaTrwalego d, DateOnly pierwszy, MetodaAmortyzacji? metoda, Action<string, string> blad)
    {
        if (d.OtwarcieDo is not { } koniec)
        {
            foreach (var pole in new[] { ("otwarcieUmorzenie", d.OtwarcieUmorzenie), ("otwarcieWTymRoku", d.OtwarcieWTymRoku), ("otwarcieKoszt", d.OtwarcieKoszt) }.Where(p => p.Item2 is not null))
            {
                blad(pole.Item1, "Podaj też ostatni miesiąc dotychczasowych odpisów.");
            }

            return;
        }

        var miesiac = MiesiacAmortyzacji.Z(koniec);
        if (miesiac < MiesiacAmortyzacji.Z(pierwszy))
        {
            blad("otwarcieDo", $"Ostatni miesiąc dotychczasowych odpisów nie może być wcześniejszy niż pierwszy odpis ({pierwszy:yyyy-MM}).");
        }

        if (d.OtwarcieUmorzenie is not { } suma || !Kwota(suma) || suma > d.WartoscPoczatkowa)
        {
            blad("otwarcieUmorzenie", "Suma dotychczasowych odpisów: dodatnia, w złotych i groszach, najwyżej wartość początkowa.");
            return;
        }

        if (metoda?.Algorytm == AlgorytmAmortyzacji.Jednorazowy && suma != d.WartoscPoczatkowa)
        {
            blad("otwarcieUmorzenie", "Przy odpisie jednorazowym suma dotychczasowych odpisów równa się wartości początkowej.");
        }

        // W grudniu odpisy roku są już rozliczone; w trakcie roku od nich zależą JPK_ST i podstawa metody degresywnej.
        if (d.OtwarcieWTymRoku is null && miesiac.Miesiac < 12 && suma < d.WartoscPoczatkowa)
        {
            blad("otwarcieWTymRoku", $"Podaj, ile z tych odpisów przypada na {miesiac.Rok} r.");
        }

        foreach (var (pole, kwota) in new[] { ("otwarcieWTymRoku", d.OtwarcieWTymRoku), ("otwarcieKoszt", d.OtwarcieKoszt) })
        {
            if (kwota is { } k && (k < 0m || k > suma || decimal.Round(k, 2) != k))
            {
                blad(pole, "Kwota od 0 do sumy dotychczasowych odpisów.");
            }
        }
    }
}
