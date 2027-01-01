using MojeKpir.Domain.Kpir;

namespace MojeKpir.Domain.SrodkiTrwale;

public enum RodzajSrodkaTrwalego
{
    /// <summary>Środek trwały (art. 22a) — z symbolem KŚT.</summary>
    SrodekTrwaly = 1,

    /// <summary>Wartość niematerialna i prawna (art. 22b) — bez KŚT, okres amortyzacji wg art. 22m.</summary>
    Wnip = 2,
}

/// <summary>Sposób dokonywania odpisów (art. 22h ust. 4): co miesiąc, co kwartał albo jednorazowo na koniec roku.</summary>
public enum OkresOdpisow
{
    Miesieczny = 1,
    Kwartalny = 2,
    Roczny = 3,
}

/// <summary>Algorytm wyliczania planu — kod (strategia); metody i ich warunki są danymi reguły <c>st.metody_amortyzacji</c>.</summary>
public enum AlgorytmAmortyzacji
{
    /// <summary>Równe odpisy od wartości początkowej (art. 22i; też stawki indywidualne art. 22j i WNiP art. 22m).</summary>
    Liniowy = 1,

    /// <summary>Od wartości netto na początek roku ze współczynnikiem, z przejściem na liniową (art. 22k ust. 1).</summary>
    Degresywny = 2,

    /// <summary>Cała wartość jednym odpisem (art. 22f ust. 3, art. 22k ust. 7 i 14).</summary>
    Jednorazowy = 3,
}

/// <summary>Miesiąc odpisu jednorazowego: oddania do używania albo następny (art. 22f ust. 3); od miesiąca wprowadzenia do końca roku (art. 22k ust. 8).</summary>
public enum MiesiacOdpisuJednorazowego
{
    PrzyjecieLubNastepny = 1,
    OdWprowadzeniaWRoku = 2,
}

/// <summary>
/// Wariant metody (np. okres minimalny art. 22j/22m): zawężenie grup KŚT i przedziału wartości początkowej, minimalny okres amortyzacji
/// (stawka ≤ 1200 / <see cref="MinMiesiecy"/>) albo stała stawka (np. spółdzielcze prawo do lokalu użytkowego — 2,5%).
/// </summary>
public sealed record WariantMetodyAmortyzacji(
    string Kod,
    string Jednostka,
    IReadOnlyList<string>? GrupyKst = null,
    decimal? WartoscOd = null,
    decimal? WartoscDo = null,
    int? MinMiesiecy = null,
    decimal? StalaStawkaProc = null) : IPozycjaSlownikaKpir;

/// <summary>
/// Metoda amortyzacji (reguła <c>st.metody_amortyzacji</c>, ADR-072): algorytm z rejestru, dopuszczalne rodzaje i grupy KŚT (prefiksy symboli),
/// wyłączenia, stawka z Wykazu i maksymalny współczynnik, warianty, progi wartości, roczny limit (reguła <c>st.limity_jednorazowe</c>),
/// miesiąc odpisu jednorazowego i wymagane oświadczenia podatnika. Nowa metoda = nowy rekord danych.
/// </summary>
public sealed record MetodaAmortyzacji(
    string Kod,
    string Jednostka,
    AlgorytmAmortyzacji Algorytm,
    IReadOnlyList<RodzajSrodkaTrwalego> Rodzaje,
    IReadOnlyList<string>? GrupyKst = null,
    IReadOnlyList<string>? WykluczoneKst = null,
    bool StawkaZWykazu = false,
    decimal MaksWspolczynnik = 1m,
    IReadOnlyList<WariantMetodyAmortyzacji>? Warianty = null,
    decimal? MinWartosc = null,
    decimal? MaksWartosc = null,
    bool LimitRoczny = false,
    MiesiacOdpisuJednorazowego? MiesiacOdpisu = null,
    IReadOnlyList<string>? WymaganeOswiadczenia = null) : IPozycjaSlownikaKpir
{
    public bool Obejmuje(string? symbolKst) =>
        (GrupyKst is not { Count: > 0 } || (symbolKst is not null && GrupyKst.Any(symbolKst.StartsWith)))
        && (symbolKst is null || WykluczoneKst is null || !WykluczoneKst.Any(symbolKst.StartsWith));
}

/// <summary>Pozycja Wykazu rocznych stawek amortyzacyjnych (załącznik nr 1 do ustawy o PIT) — reguła <c>st.wykaz_stawek</c>.</summary>
public sealed record PozycjaWykazuStawek(string Pozycja, decimal Stawka, string Symbol, string Opis)
{
    /// <summary>Pozycje, których symbol (grupa, podgrupa lub rodzaj) jest prefiksem symbolu KŚT środka — kandydaci do wyboru stawki.</summary>
    public static IReadOnlyList<PozycjaWykazuStawek> Dla(IReadOnlyList<PozycjaWykazuStawek> wykaz, string? symbolKst) =>
        symbolKst is null ? [] : [.. wykaz.Where(p => symbolKst.StartsWith(p.Symbol, StringComparison.Ordinal))];
}

/// <summary>Roczny limit odpisów jednorazowych metody (art. 22k ust. 7 i 12 — 50 000 euro w złotych; art. 22k ust. 14 — 100 000 zł).</summary>
public sealed record LimitJednorazowejAmortyzacji(string Metoda, decimal KwotaPln, string Jednostka);

/// <summary>Pole wzoru księgi, do którego trafia zbiorczy zapis odpisów (objaśnienia wzoru: „pozostałe wydatki” — amortyzacja środków trwałych).</summary>
public sealed record KsiegowanieAmortyzacji(string PoleKwoty, string Jednostka);

/// <summary>Miesiąc kalendarzowy planu i odpisów.</summary>
public readonly record struct MiesiacAmortyzacji(int Rok, int Miesiac) : IComparable<MiesiacAmortyzacji>
{
    public static MiesiacAmortyzacji Z(DateOnly data) => new(data.Year, data.Month);

    public int Indeks => (Rok * 12) + Miesiac - 1;

    public MiesiacAmortyzacji Nastepny() => Miesiac == 12 ? new(Rok + 1, 1) : new(Rok, Miesiac + 1);

    public DateOnly Ostatni => new DateOnly(Rok, Miesiac, 1).AddMonths(1).AddDays(-1);

    public int CompareTo(MiesiacAmortyzacji other) => Indeks.CompareTo(other.Indeks);

    public static bool operator <(MiesiacAmortyzacji a, MiesiacAmortyzacji b) => a.Indeks < b.Indeks;

    public static bool operator >(MiesiacAmortyzacji a, MiesiacAmortyzacji b) => a.Indeks > b.Indeks;

    public static bool operator <=(MiesiacAmortyzacji a, MiesiacAmortyzacji b) => a.Indeks <= b.Indeks;

    public static bool operator >=(MiesiacAmortyzacji a, MiesiacAmortyzacji b) => a.Indeks >= b.Indeks;
}

/// <summary>Miesięczna pozycja planu: odpis przypadający za miesiąc, umorzenie narastająco i wartość księgowa netto po odpisie.</summary>
public sealed record PozycjaPlanuAmortyzacji(int Rok, int Miesiac, decimal Kwota, decimal Umorzenie, decimal WartoscNetto);

/// <summary>
/// Stan środka amortyzowanego przed przejściem na program: odpisy od pierwszego miesiąca do <paramref name="Do"/> włącznie. <paramref name="WTymRoku"/> — ich część
/// z roku miesiąca <paramref name="Do"/>, <paramref name="Koszt"/> — część zaliczona do kosztów podatkowych.
/// </summary>
public sealed record StanOtwarciaSrodka(MiesiacAmortyzacji Do, decimal Umorzenie, decimal WTymRoku, decimal Koszt);

/// <summary>
/// Wejście algorytmu planu (deterministyczne: te same dane → ten sam plan). <paramref name="Przerwa"/> — miesiące bez amortyzacji (art. 22c pkt 5);
/// plan przesuwa się o nie, a suma odpisów się nie zmienia.
/// </summary>
public sealed record ParametryPlanu(
    AlgorytmAmortyzacji Algorytm,
    decimal WartoscPoczatkowa,
    decimal StawkaProc,
    decimal StawkaWykazuProc,
    MiesiacAmortyzacji Start,
    MiesiacAmortyzacji? Koniec,
    IReadOnlyList<(MiesiacAmortyzacji Od, decimal Kwota)> Zwiekszenia,
    StanOtwarciaSrodka? Otwarcie = null,
    Func<MiesiacAmortyzacji, bool>? Przerwa = null);

/// <summary>Strategia wyliczania planu (rejestr <see cref="AlgorytmyAmortyzacji"/>).</summary>
public interface IAlgorytmAmortyzacji
{
    AlgorytmAmortyzacji Kod { get; }

    IReadOnlyList<PozycjaPlanuAmortyzacji> Plan(ParametryPlanu p);
}

/// <summary>
/// Plan amortyzacji (art. 22h–22k): odpisy miesięczne zaokrąglone do groszy, ostatni odpis wyrównuje do wartości początkowej
/// (suma odpisów = wartość początkowa + zwiększenia; reszta z zaokrągleń, najwyżej 0,005 zł na odpis, trafia do ostatniego odpisu); zwiększenie wartości (art. 22g ust. 17) działa od miesiąca następnego po zwiększeniu;
/// plan kończy się w miesiącu zbycia/likwidacji (art. 22h ust. 1 pkt 1). Horyzont: najwyżej <see cref="MaksymalnaLiczbaMiesiecy"/> miesięcy.
/// </summary>
public static class AlgorytmyAmortyzacji
{
    public const int MaksymalnaLiczbaMiesiecy = 1200;

    public static IReadOnlyList<IAlgorytmAmortyzacji> Wszystkie { get; } = [new Liniowy(), new Degresywny(), new Jednorazowy()];

    public static IAlgorytmAmortyzacji Dla(AlgorytmAmortyzacji kod) => Wszystkie.First(a => a.Kod == kod);

    internal static decimal Grosze(decimal wartosc) => Math.Round(wartosc, 2, MidpointRounding.AwayFromZero);

    private static List<PozycjaPlanuAmortyzacji> Iteruj(ParametryPlanu p, Func<MiesiacAmortyzacji, decimal, decimal, decimal> kwotaMiesiaca)
    {
        var plan = new List<PozycjaPlanuAmortyzacji>();
        var wartosc = p.WartoscPoczatkowa;
        var umorzenie = p.Otwarcie?.Umorzenie ?? 0m;
        var zwiekszenia = p.Zwiekszenia.OrderBy(z => z.Od).ToList();
        var m = p.Otwarcie?.Do.Nastepny() ?? p.Start;
        var wczesniejszych = m.Indeks - p.Start.Indeks;
        for (var i = 0; i < MaksymalnaLiczbaMiesiecy; i++, m = m.Nastepny())
        {
            if (p.Koniec is { } koniec && m > koniec)
            {
                break;
            }

            var przyrost = zwiekszenia.Where(z => z.Od == m).Sum(z => z.Kwota);
            wartosc += przyrost;
            var pozostalo = wartosc - umorzenie;
            if (pozostalo <= 0)
            {
                if (zwiekszenia.All(z => z.Od <= m))
                {
                    break;
                }

                continue;
            }

            if (p.Przerwa?.Invoke(m) == true)
            {
                continue;
            }

            var kwota = Math.Min(Math.Max(kwotaMiesiaca(m, wartosc, umorzenie), 0.01m), pozostalo);
            if (pozostalo - kwota <= 0.005m * (wczesniejszych + plan.Count + 1))
            {
                // Reszta wynika wyłącznie z zaokrągleń odpisów do groszy — wyrównanie w ostatnim odpisie zamiast odpisu „groszowego”.
                kwota = pozostalo;
            }

            umorzenie += kwota;
            plan.Add(new PozycjaPlanuAmortyzacji(m.Rok, m.Miesiac, kwota, umorzenie, wartosc - umorzenie));
        }

        return plan;
    }

    private sealed class Liniowy : IAlgorytmAmortyzacji
    {
        public AlgorytmAmortyzacji Kod => AlgorytmAmortyzacji.Liniowy;

        public IReadOnlyList<PozycjaPlanuAmortyzacji> Plan(ParametryPlanu p) => Iteruj(p, (_, wartosc, _) => Grosze(wartosc * p.StawkaProc / 1200m));
    }

    /// <summary>
    /// Art. 22k ust. 1: w pierwszym roku od wartości początkowej, w kolejnych od wartości netto na początek roku, stawką z Wykazu × współczynnik;
    /// od roku, w którym tak liczona roczna kwota byłaby niższa od rocznej kwoty liniowej (stawka z Wykazu od wartości początkowej), dalej liniowo.
    /// Zwiększenie w trakcie roku podnosi podstawę roku od miesiąca następnego (interpretacja — ADR-072, BACKLOG).
    /// </summary>
    private sealed class Degresywny : IAlgorytmAmortyzacji
    {
        public AlgorytmAmortyzacji Kod => AlgorytmAmortyzacji.Degresywny;

        public IReadOnlyList<PozycjaPlanuAmortyzacji> Plan(ParametryPlanu p)
        {
            var liniowo = false;
            var rok = 0;
            var podstawa = 0m;
            var wartoscNaPoczatek = 0m;
            return Iteruj(p, (m, wartosc, umorzenie) =>
            {
                if (m.Rok != rok)
                {
                    rok = m.Rok;
                    podstawa = wartosc - umorzenie + (p.Otwarcie is { } o && o.Do.Rok == m.Rok ? o.WTymRoku : 0m);
                    wartoscNaPoczatek = wartosc;
                    if (m.Rok > p.Start.Rok && !liniowo && podstawa * p.StawkaProc < wartosc * p.StawkaWykazuProc)
                    {
                        liniowo = true;
                    }
                }

                return liniowo
                    ? Grosze(wartosc * p.StawkaWykazuProc / 1200m)
                    : Grosze((podstawa + (wartosc - wartoscNaPoczatek)) * p.StawkaProc / 1200m);
            });
        }
    }

    private sealed class Jednorazowy : IAlgorytmAmortyzacji
    {
        public AlgorytmAmortyzacji Kod => AlgorytmAmortyzacji.Jednorazowy;

        public IReadOnlyList<PozycjaPlanuAmortyzacji> Plan(ParametryPlanu p) =>
            p.Otwarcie is not null || (p.Koniec is { } koniec && p.Start > koniec)
                ? []
                : [new PozycjaPlanuAmortyzacji(p.Start.Rok, p.Start.Miesiac, p.WartoscPoczatkowa, p.WartoscPoczatkowa, 0m)];
    }
}
