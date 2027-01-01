using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Pojazdy;

/// <summary>Rodzaj pojazdu z reguł: <paramref name="Osobowy"/> — samochód osobowy w rozumieniu ustawy o PIT, <paramref name="VatOgraniczony"/> — odliczenie wg art. 86a ustawy o VAT.</summary>
public sealed record RodzajPojazdu(string Kod, bool Osobowy, bool VatOgraniczony, string Jednostka);

/// <summary>
/// Tytuł do używania pojazdu. <paramref name="ProcentKup"/> — stała część każdego wydatku będąca kosztem (własny samochód poza firmą);
/// <paramref name="WartoscOplatyZUbezpieczenia"/> — limit opłat liczony od wartości z polisy.
/// </summary>
public sealed record TytulPojazdu(string Kod, string Jednostka, bool SrodekTrwaly = false, decimal? ProcentKup = null, bool WartoscOplatyZUbezpieczenia = false);

/// <summary>Kwota, od której zależy proporcja wydatku będąca kosztem.</summary>
public enum LimitWydatku
{
    Brak = 0,

    /// <summary>Składka zależna od wartości samochodu.</summary>
    Ubezpieczenie = 1,

    /// <summary>Opłata z umowy leasingu, najmu lub podobnej.</summary>
    Oplata = 2,
}

/// <summary>Rodzaj wydatku na pojazd. <paramref name="WgUzytkowania"/> — część będąca kosztem zależy od sposobu używania; <paramref name="Tytuly"/> — puste oznacza każdy tytuł.</summary>
public sealed record WydatekPojazdu(string Kod, string Jednostka, bool WgUzytkowania = false, LimitWydatku Limit = LimitWydatku.Brak, IReadOnlyList<string>? Tytuly = null)
{
    /// <summary>Kody wydatków z <c>pojazdy.wydatki</c>, na które dzieli się opłata leasingowa.</summary>
    public const string LeasingKapital = "leasing_kapital";

    public const string LeasingOdsetki = "leasing_odsetki";

    public bool Dla(string tytul) => Tytuly is not { Count: > 0 } || Tytuly.Contains(tytul, StringComparer.Ordinal);
}

/// <summary>Limit wartości samochodu osobowego; pasuje pierwszy z listy. Brak danych o emisji nie spełnia warunku <paramref name="EmisjaPonizej"/>.</summary>
public sealed record LimitWartosciPojazdu(string Kod, decimal Kwota, string Jednostka, IReadOnlyList<string>? Napedy = null, int? EmisjaPonizej = null)
{
    public bool Pasuje(string naped, int? emisja) =>
        (Napedy is not { Count: > 0 } || Napedy.Contains(naped, StringComparer.Ordinal)) && (EmisjaPonizej is not { } prog || emisja < prog);

    public static LimitWartosciPojazdu? Dla(IReadOnlyList<LimitWartosciPojazdu> limity, string naped, int? emisja)
    {
        ArgumentNullException.ThrowIfNull(limity);
        return limity.FirstOrDefault(l => l.Pasuje(naped, emisja));
    }
}

/// <summary>Podstawa uznania pojazdu za używany wyłącznie w działalności.</summary>
public sealed record PodstawaWylacznosci(
    string Kod, string Jednostka, bool WymagaEwidencji = false, bool WymagaVat26 = false, bool Vat100 = false, bool Kup100 = false, bool BezLimituAmortyzacji = false);

public sealed record ZasadyPojazdow(decimal ProcentVatMieszany, decimal ProcentKupMieszany, decimal LimitUbezpieczenia, int DzienVat26, IReadOnlyList<string> SymboleKst);

/// <summary>Komplet reguł pojazdów obowiązujących w danym dniu.</summary>
public sealed record RegulyPojazdow(
    IReadOnlyList<RodzajPojazdu> Rodzaje,
    IReadOnlyList<TytulPojazdu> Tytuly,
    IReadOnlyList<WydatekPojazdu> Wydatki,
    IReadOnlyList<PodstawaWylacznosci> Podstawy,
    IReadOnlyList<LimitWartosciPojazdu> Limity,
    ZasadyPojazdow Zasady)
{
    /// <summary>Kody napędów wymienione w limitach; każdy inny napęd to <see cref="NapedPozostaly"/>.</summary>
    public const string NapedPozostaly = "spalinowy_hybrydowy";

    /// <summary>Przesuwa termin z dnia wolnego na najbliższy roboczy (art. 12 § 5 Ordynacji podatkowej).</summary>
    public Func<DateOnly, DateOnly> DzienRoboczy { get; init; } = d => d;

    public IReadOnlyList<string> Napedy => [.. Limity.SelectMany(l => l.Napedy ?? []).Distinct(StringComparer.Ordinal), NapedPozostaly];
}

/// <summary>Podatkowe rozliczenie wydatku na pojazd: część VAT do odliczenia, część będąca kosztem i — gdy obowiązuje — proporcja <paramref name="Limit"/> / <paramref name="Wartosc"/>.</summary>
public sealed record RozliczenieWydatkuPojazdu(decimal ProcentVat, decimal ProcentKup, decimal? Limit, decimal? Wartosc, IReadOnlyList<string> Ostrzezenia);

/// <summary>Rozlicza wydatek wg stanu pojazdu i reguł z dnia wydatku (ADR-091).</summary>
public static class RozliczaniePojazdu
{
    public const string OstrzezenieBrakVat26 = "pojazd.ostrzezenie.brak_vat26";
    public const string OstrzezenieVat26DoZlozenia = "pojazd.ostrzezenie.vat26_do_zlozenia";
    public const string OstrzezenieVat26PoTerminie = "pojazd.ostrzezenie.vat26_po_terminie";
    public const string OstrzezenieBrakEmisji = "pojazd.ostrzezenie.brak_emisji";
    public const string OstrzezenieEwidencja = "pojazd.ostrzezenie.ewidencja_niezamknieta";
    public const string OstrzezenieSprzedany = "pojazd.ostrzezenie.poza_okresem";

    public static Result<RozliczenieWydatkuPojazdu> Rozlicz(Pojazd pojazd, string wydatekKod, DateOnly dzien, DateOnly dzis, RegulyPojazdow reguly)
    {
        ArgumentNullException.ThrowIfNull(pojazd);
        ArgumentNullException.ThrowIfNull(reguly);
        var rodzaj = reguly.Rodzaje.FirstOrDefault(r => r.Kod == pojazd.Rodzaj);
        var tytul = reguly.Tytuly.FirstOrDefault(t => t.Kod == pojazd.Tytul);
        if (rodzaj is null || tytul is null)
        {
            return Error.BusinessRule("pojazd.brak_regul", "Reguły z dnia wydatku nie obejmują rodzaju lub tytułu tego pojazdu.");
        }

        if (reguly.Wydatki.FirstOrDefault(w => w.Kod == wydatekKod) is not { } wydatek || !wydatek.Dla(tytul.Kod))
        {
            return Error.BusinessRule("pojazd.wydatek_niedostepny", "Ten rodzaj wydatku nie dotyczy pojazdu używanego na tej podstawie.");
        }

        var ostrzezenia = new List<string>();
        if (dzien < pojazd.DataOd || dzien > pojazd.DataDo)
        {
            ostrzezenia.Add(OstrzezenieSprzedany);
        }

        var okres = pojazd.NaDzien(dzien);
        var podstawa = okres is { Sposob: SposobUzytkowania.Wylaczny } ? reguly.Podstawy.FirstOrDefault(p => p.Kod == okres.Podstawa) : null;
        var vat = ProcentVat(rodzaj, okres, podstawa, dzien, dzis, reguly, ostrzezenia);
        if (podstawa is { WymagaEwidencji: true } && pojazd.ZaleglaEwidencja(dzis))
        {
            ostrzezenia.Add(OstrzezenieEwidencja);
        }

        if (!rodzaj.Osobowy)
        {
            return new RozliczenieWydatkuPojazdu(vat, 100m, null, null, ostrzezenia);
        }

        // Własny samochód poza majątkiem firmy: stała część każdego wydatku, bez proporcji od wartości.
        if (tytul.ProcentKup is { } staly)
        {
            return new RozliczenieWydatkuPojazdu(vat, staly, null, null, ostrzezenia);
        }

        var kup = wydatek.WgUzytkowania && podstawa is not { Kup100: true } ? reguly.Zasady.ProcentKupMieszany : 100m;
        if (wydatek.Limit == LimitWydatku.Brak)
        {
            return new RozliczenieWydatkuPojazdu(vat, kup, null, null, ostrzezenia);
        }

        var zPolisy = wydatek.Limit == LimitWydatku.Ubezpieczenie || tytul.WartoscOplatyZUbezpieczenia;
        if ((zPolisy ? pojazd.WartoscUbezpieczenia : pojazd.Wartosc) is not { } wartosc)
        {
            return zPolisy
                ? Error.BusinessRule("pojazd.brak_wartosci_polisy", "Uzupełnij w pojeździe wartość przyjętą do ubezpieczenia — od niej zależy część będąca kosztem.")
                : Error.BusinessRule("pojazd.brak_wartosci", "Uzupełnij w pojeździe wartość samochodu z umowy — od niej zależy część opłaty będąca kosztem.");
        }

        decimal kwota;
        if (wydatek.Limit == LimitWydatku.Ubezpieczenie)
        {
            kwota = reguly.Zasady.LimitUbezpieczenia;
        }
        else if (LimitWartosciPojazdu.Dla(reguly.Limity, pojazd.Naped, pojazd.EmisjaCo2) is { } limit)
        {
            kwota = limit.Kwota;
            if (pojazd.EmisjaCo2 is null && wartosc > kwota && reguly.Limity.Any(l => l.EmisjaPonizej is not null && l.Kwota > kwota && l.Napedy is not { Count: > 0 }))
            {
                ostrzezenia.Add(OstrzezenieBrakEmisji);
            }
        }
        else
        {
            return Error.BusinessRule("pojazd.brak_regul", "Reguły z dnia wydatku nie obejmują rodzaju lub tytułu tego pojazdu.");
        }

        return kwota >= wartosc
            ? new RozliczenieWydatkuPojazdu(vat, kup, null, null, ostrzezenia)
            : new RozliczenieWydatkuPojazdu(vat, kup, kwota, wartosc, ostrzezenia);
    }

    /// <summary>Jaką część podatku od wydatków na pojazd wolno odliczyć danego dnia (art. 86a ustawy o VAT).</summary>
    public static decimal ProcentVat(Pojazd pojazd, DateOnly dzien, DateOnly dzis, RegulyPojazdow reguly)
    {
        ArgumentNullException.ThrowIfNull(pojazd);
        ArgumentNullException.ThrowIfNull(reguly);
        var okres = pojazd.NaDzien(dzien);
        return ProcentVat(
            reguly.Rodzaje.FirstOrDefault(r => r.Kod == pojazd.Rodzaj), okres,
            okres is { Sposob: SposobUzytkowania.Wylaczny } ? reguly.Podstawy.FirstOrDefault(p => p.Kod == okres.Podstawa) : null, dzien, dzis, reguly, []);
    }

    private static decimal ProcentVat(
        RodzajPojazdu? rodzaj, OkresUzytkowania? okres, PodstawaWylacznosci? podstawa, DateOnly dzien, DateOnly dzis, RegulyPojazdow reguly, List<string> ostrzezenia) =>
        rodzaj is { VatOgraniczony: false } || (podstawa is { Vat100: true } && Vat26Zlozony(okres!, podstawa, dzien, dzis, reguly, ostrzezenia)) ? 100m : reguly.Zasady.ProcentVatMieszany;

    /// <summary>Ostatni dzień na złożenie informacji VAT-26 (art. 86a ust. 12 ustawy o VAT): wskazany dzień miesiąca po miesiącu pierwszego wydatku, przesunięty na dzień roboczy.</summary>
    public static DateOnly TerminVat26(OkresUzytkowania okres, RegulyPojazdow reguly)
    {
        ArgumentNullException.ThrowIfNull(okres);
        ArgumentNullException.ThrowIfNull(reguly);
        var pierwszy = okres.PierwszyWydatek ?? okres.Od;
        return reguly.DzienRoboczy(new DateOnly(pierwszy.Year, pierwszy.Month, 1).AddMonths(1).AddDays(reguly.Zasady.DzienVat26 - 1));
    }

    /// <summary>Informacja złożona po terminie działa od pierwszego dnia miesiąca złożenia (art. 86a ust. 13 ustawy o VAT).</summary>
    private static bool Vat26Zlozony(OkresUzytkowania okres, PodstawaWylacznosci podstawa, DateOnly dzien, DateOnly dzis, RegulyPojazdow reguly, List<string> ostrzezenia)
    {
        if (!podstawa.WymagaVat26)
        {
            return true;
        }

        var termin = TerminVat26(okres, reguly);
        if (okres.Vat26 is { } zlozono)
        {
            if (zlozono <= termin || dzien >= new DateOnly(zlozono.Year, zlozono.Month, 1))
            {
                return true;
            }

            ostrzezenia.Add(OstrzezenieVat26PoTerminie);
            return false;
        }

        ostrzezenia.Add(dzis <= termin ? OstrzezenieVat26DoZlozenia : OstrzezenieBrakVat26);
        return dzis <= termin;
    }
}
