using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Application.Zus;

public interface IZusRepository
{
    void Add(UstawieniaZus ustawienia);

    void Remove(UstawieniaZus ustawienia);

    void Add(SkladkiZus skladki);

    void Add(PlatnoscZus platnosc);

    void Remove(PlatnoscZus platnosc);

    /// <summary>Punkty osi czasu ustawień, rosnąco wg daty.</summary>
    Task<IReadOnlyList<UstawieniaZus>> UstawieniaAsync(CancellationToken cancellationToken);

    /// <summary>Wszystkie zatwierdzone wersje składek (najwyżej kilkanaście rocznie), rosnąco wg miesiąca i wersji.</summary>
    Task<IReadOnlyList<SkladkiZus>> SkladkiAsync(CancellationToken cancellationToken);

    /// <summary>Wszystkie wpłaty (najwyżej kilkanaście rocznie), rosnąco wg daty.</summary>
    Task<IReadOnlyList<PlatnoscZus>> PlatnosciAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Wyliczenie składek na bieżąco: ustawienia i ulgi firmy, dochód z księgi, zapłacone składki, zasady z danych reguł.
/// Dane roku są wczytywane raz na żądanie.
/// </summary>
public sealed class LiczenieZus(
    IZusRepository zus, IFirmaRepository firmy, IUlgaFirmyRepository ulgi, IStanPoczatkowyRepository stany, IWpisKpirRepository wpisy, IOkresKpirRepository okresy,
    ISpisZNaturyRepository spisy, IRuleSetResolver reguly, IEnumerable<IWariantSkladekSpolecznych> warianty, IEnumerable<ISkladkaZdrowotnaStrategy> zdrowotne, DniWolneKatalog dniWolne,
    IEnumerable<IPrzychodyEwidencji> ewidencje)
{
    internal const string FunduszeNieogloszone = "zus.ostrzezenie.fundusze_nieogloszone";

    public static readonly Error BrakFormy = Error.BusinessRule("zus.brak_formy", "Ustaw w danych firmy formę opodatkowania — zależy od niej składka zdrowotna.");

    public static readonly Error PrzedDzialalnoscia = Error.BusinessRule("zus.przed_dzialalnoscia", "W tym miesiącu firma jeszcze nie prowadziła działalności albo ewidencji w systemie.");

    private readonly Dictionary<int, WynikRokuZus> _lata = [];
    private Stan? _stan;

    internal sealed record Stan(
        Firma? Firma, IReadOnlyList<UlgaFirmy> Ulgi, IReadOnlyList<UstawieniaZus> Ustawienia, IReadOnlyList<SkladkiZus> Skladki, IReadOnlyList<PlatnoscZus> Platnosci,
        IReadOnlyList<StanPoczatkowy> StanyPoczatkowe);

    internal sealed record Miesiac(DateOnly Poczatek, KwotySkladekZus Kwoty, DateOnly Termin, IReadOnlyList<string> Ostrzezenia, bool Zawieszony = false);

    internal sealed record RokZdrowotnej(
        string Forma, int Miesiace, decimal Podstawa, WynikSkladkiZdrowotnej Skladka, decimal Nalezne, decimal Zaplacone, DateOnly Termin, IReadOnlyList<string> Ostrzezenia);

    internal async Task<Stan> StanAsync(CancellationToken ct) => _stan ??= new Stan(
        await firmy.GetAsync(ct).ConfigureAwait(false), await ulgi.ListAsync(ct).ConfigureAwait(false), await zus.UstawieniaAsync(ct).ConfigureAwait(false),
        await zus.SkladkiAsync(ct).ConfigureAwait(false), await zus.PlatnosciAsync(ct).ConfigureAwait(false),
        [.. (await stany.ListAsync(ct).ConfigureAwait(false)).Where(s => s.Status == StatusStanuPoczatkowego.Zatwierdzony)]);

    /// <summary>Pierwszy miesiąc liczony w systemie: późniejsza z dat rozpoczęcia działalności i ewidencji.</summary>
    internal static DateOnly? PierwszyMiesiac(Stan stan)
    {
        if (stan.Firma?.DataRozpoczeciaEwidencji is not { } ewidencja)
        {
            return null;
        }

        var start = stan.Firma.DataRozpoczeciaDzialalnosci is { } d && d > ewidencja ? d : ewidencja;
        return MiesiacZus.Poczatek(start);
    }

    internal async Task<Result<Miesiac>> MiesiacAsync(DateOnly miesiac, CancellationToken ct)
    {
        miesiac = MiesiacZus.Poczatek(miesiac);
        var stan = await StanAsync(ct).ConfigureAwait(false);
        if (PierwszyMiesiac(stan) is not { } pierwszy || miesiac < pierwszy)
        {
            return PrzedDzialalnoscia;
        }

        if (Forma(stan, miesiac) is not { } forma)
        {
            return BrakFormy;
        }

        var ostrzezenia = new List<string>();
        var zestaw = await ZasadySpolecznychAsync(miesiac, ostrzezenia, ct).ConfigureAwait(false);
        if (zestaw.IsFailure)
        {
            return zestaw.Error;
        }

        var (zasady, kwoty, fundusze) = zestaw.Value;
        var ustawienie = Ustawienie(stan, miesiac);
        if (ustawienie is null)
        {
            ostrzezenia.Add("zus.ostrzezenie.brak_ustawien");
        }

        // Roczne ograniczenie podstawy wymaga podstaw z wcześniejszych miesięcy roku: zatwierdzonych albo wyliczonych.
        var podstawy = 0m;
        for (var m = new DateOnly(miesiac.Year, 1, 1); m < miesiac; m = m.AddMonths(1))
        {
            if (m >= pierwszy)
            {
                podstawy += stan.Skladki.LastOrDefault(s => s.Miesiac == m)?.Kwoty.Spoleczne.Podstawa
                    ?? (await SpoleczneAsync(stan, m, podstawy, zasady, kwoty, fundusze, [], ct).ConfigureAwait(false)).Skladki.Podstawa;
            }
        }

        var spoleczne = await SpoleczneAsync(stan, miesiac, podstawy, zasady, kwoty, fundusze, ostrzezenia, ct).ConfigureAwait(false);
        var zdrowotna = await ZdrowotnaAsync(stan, miesiac, forma, ostrzezenia, ct).ConfigureAwait(false);
        if (zdrowotna.IsFailure)
        {
            return zdrowotna.Error;
        }

        var z = zdrowotna.Value;
        return new Miesiac(
            miesiac,
            new KwotySkladekZus(spoleczne.Przebieg.Wariant.Kod, forma, spoleczne.Przebieg.DniUbezpieczenia, spoleczne.Skladki, z.PodstawaObliczen, z.Podstawa, z.Skladka),
            DzienRoboczy.Przesun(zasady.Termin(miesiac), PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny), ostrzezenia, Zawieszony(stan, miesiac));
    }

    /// <summary>Roczne rozliczenie składki zdrowotnej (art. 81 ust. 2, 2b, 2e, 2i–2l). Dla roku w toku — prognoza z danych do dziś.</summary>
    internal async Task<Result<RokZdrowotnej>> RokAsync(int rok, DateOnly dzis, CancellationToken ct)
    {
        var stan = await StanAsync(ct).ConfigureAwait(false);
        if (PierwszyMiesiac(stan) is not { } pierwszy || pierwszy.Year > rok)
        {
            return PrzedDzialalnoscia;
        }

        var koniec = new DateOnly(rok, 12, 31);
        if (Forma(stan, koniec) is not { } forma)
        {
            return BrakFormy;
        }

        var strategia = Strategia(forma);
        var zasady = await ZasadyZdrowotnejAsync(strategia, strategia.OdPrzychodu ? koniec : new DateOnly(rok, 2, 1), ct).ConfigureAwait(false);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        var ostrzezenia = new List<string>();
        var startDzialalnosci = stan.Firma?.DataRozpoczeciaDzialalnosci is { } d && d.Year == rok ? d.Month : 1;
        var wynik = await WynikRokuAsync(stan, rok, ct).ConfigureAwait(false);
        decimal kwota;
        if (strategia.OdPrzychodu)
        {
            kwota = wynik.PrzychodOdPoczatku(12);
            await OstrzezEwidencjaAsync(rok, 12, ostrzezenia, ct).ConfigureAwait(false);
        }
        else
        {
            // Dochód roczny z różnicą remanentów (art. 24 ust. 2 ustawy o PIT), stan początkowy i odliczenie zapłaconych składek.
            var roczny = await RozliczenieRoczneKpirSupport.DochodAsync(wpisy, spisy, reguly, rok, 0m, ct).ConfigureAwait(false);
            if (roczny.IsFailure)
            {
                return roczny.Error;
            }

            var poczatek = stan.StanyPoczatkowe.FirstOrDefault(s => s.Rok == rok)?.Wartosci;
            kwota = roczny.Value.Dochod - wynik.Miesiace.Sum(m => m.DochodZawieszenia) + (poczatek?.PrzychodNarastajaco ?? 0m) - (poczatek?.KosztyNarastajaco ?? 0m) - wynik.Miesiace.Sum(m => m.SkladkiSpoleczne);
        }

        // Rok składkowy (dochód) trwa od lutego do stycznia, przy ryczałcie jest rokiem kalendarzowym.
        var pierwszySkladkowy = strategia.OdPrzychodu ? new DateOnly(rok, 1, 1) : new DateOnly(rok, 2, 1);
        var miesiaceSkladkowe = Enumerable.Range(0, 12).Select(i => pierwszySkladkowy.AddMonths(i)).Where(m => m >= pierwszy && m <= dzis).ToList();
        var nalezne = 0m;
        foreach (var m in miesiaceSkladkowe)
        {
            if (stan.Skladki.LastOrDefault(s => s.Miesiac == m) is { } zatwierdzone)
            {
                nalezne += zatwierdzone.Kwoty.Zdrowotna;
                continue;
            }

            var skladka = await ZdrowotnaAsync(stan, m, Forma(stan, m) ?? forma, [], ct).ConfigureAwait(false);
            if (skladka.IsFailure)
            {
                return skladka.Error;
            }

            nalezne += skladka.Value.Skladka;
        }

        var poczatkowe = stan.StanyPoczatkowe.FirstOrDefault(s => s.Rok == rok)?.Wartosci.SkladkiZdrowotneZaplacone ?? 0m;
        var ostatniSkladkowy = pierwszySkladkowy.AddMonths(11);
        var zaplacone = poczatkowe + stan.Platnosci
            .Where(p => p.Rodzaj == RodzajPlatnosciZus.Skladki && p.Miesiac >= pierwszySkladkowy && p.Miesiac <= ostatniSkladkowy).Sum(p => p.Zdrowotna);
        if (dzis < ostatniSkladkowy.AddMonths(1))
        {
            ostrzezenia.Add("zus.ostrzezenie.rok_w_toku");
        }

        var miesiacRozliczenia = zasady.Value.Ryczalt?.MiesiacRozliczeniaRocznego ?? zasady.Value.OdDochodu!.MiesiacRozliczeniaRocznego;
        var zasadySkladek = (await reguly.ForAsync(new DateOnly(rok + 1, miesiacRozliczenia, 1), ct).ConfigureAwait(false)).Get(ZusRuleKeys.Zasady);
        if (zasadySkladek.IsFailure)
        {
            return zasadySkladek.Error;
        }

        var termin = DzienRoboczy.Przesun(zasadySkladek.Value.Termin(new DateOnly(rok + 1, miesiacRozliczenia, 1)), PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny);
        var miesiace = Enumerable.Range(startDzialalnosci, 13 - startDzialalnosci).Count(m => !Zawieszony(stan, new DateOnly(rok, m, 1)));
        return new RokZdrowotnej(forma, miesiace, kwota, strategia.Roczna(kwota, miesiace, zasady.Value), nalezne + poczatkowe, zaplacone, termin, ostrzezenia);
    }

    private static string? Forma(Stan stan, DateOnly miesiac) =>
        stan.Firma?.NaDzien(RodzajUstawienia.FormaOpodatkowania, miesiac.AddDays(MiesiacZus.Dni(miesiac) - miesiac.Day))?.Wartosc;

    /// <summary>Miesiąc zawieszony w całości. Składka zdrowotna jest niepodzielna (art. 79 ust. 2), więc jeden dzień działalności wystarcza, żeby była należna.</summary>
    private static bool Zawieszony(Stan stan, DateOnly miesiac)
    {
        var start = stan.Firma?.DataRozpoczeciaDzialalnosci is { } s && s > miesiac ? s : miesiac;
        return ZawieszenieDzialalnosci.CalyOkres(stan.Ulgi, start, miesiac.AddDays(MiesiacZus.Dni(miesiac) - 1));
    }

    private static UstawieniaZus? Ustawienie(Stan stan, DateOnly miesiac) => stan.Ustawienia.LastOrDefault(u => u.ObowiazujeOd <= miesiac);

    private ISkladkaZdrowotnaStrategy Strategia(string forma) =>
        zdrowotne.FirstOrDefault(z => z.Forma == forma) ?? throw new InvalidOperationException($"Brak strategii składki zdrowotnej dla formy '{forma}'.");

    private async Task<(PrzebiegMiesiacaZus Przebieg, SkladkiSpoleczne Skladki)> SpoleczneAsync(
        Stan stan, DateOnly miesiac, decimal podstawyOdPoczatku, ZasadySkladekZus zasady, KwotyRoczneZus kwoty, FunduszeZus fundusze, List<string> ostrzezenia, CancellationToken ct,
        string? kodWariantu = null)
    {
        var dane = Ustawienie(stan, miesiac)?.Dane ?? DaneUstawienZus.Domyslne;
        var przebieg = kodWariantu is null ? Przebieg(stan, miesiac) : PrzebiegWariantu(stan, miesiac, warianty.Single(w => w.Kod == kodWariantu));
        var poprzedni = przebieg.Wariant is MalyZusPlus ? await PoprzedniRokAsync(stan, miesiac, ct).ConfigureAwait(false) : null;
        var najnizsza = przebieg.Wariant.Podstawa(new KontekstPodstawyZus(miesiac.Year, kwoty, zasady, poprzedni));
        if (najnizsza.Ostrzezenie is { } o)
        {
            ostrzezenia.Add(o);
        }

        if (kodWariantu is null)
        {
            SprawdzCzasUlgi(stan, przebieg.Wariant, miesiac, zasady, ostrzezenia);
        }

        return (przebieg, SkladkiSpoleczne.Oblicz(
            new DaneSkladekSpolecznych(
                przebieg, najnizsza, dane.ZadeklarowanaPodstawa, dane.DobrowolneChorobowe, dane.StopaWypadkowa, dane.BezFunduszy, podstawyOdPoczatku),
            zasady, kwoty, fundusze));
    }

    /// <summary>Wariant każdego dnia miesiąca wynika z ulg; podstawę wyznacza ulga o najwyższym priorytecie wśród dni objętych ubezpieczeniem.</summary>
    private PrzebiegMiesiacaZus Przebieg(Stan stan, DateOnly miesiac)
    {
        var dniMiesiaca = MiesiacZus.Dni(miesiac);
        var start = stan.Firma?.DataRozpoczeciaDzialalnosci;

        // Zwolnienie z opłacania dotyczy wyłącznie całego miesiąca (art. 17b ust. 1).
        bool Obejmuje(UlgaFirmy u, IWariantSkladekSpolecznych w, DateOnly dzien) => w.ZwolnionyZOplacania
            ? u.Od <= miesiac && (u.Do is null || u.Do >= miesiac.AddDays(dniMiesiaca - 1))
            : u.Od <= dzien && (u.Do is null || u.Do >= dzien);
        IWariantSkladekSpolecznych? wariant = null;
        IWariantSkladekSpolecznych? bezUbezpieczen = null;
        var dni = 0;
        for (var i = 0; i < dniMiesiaca; i++)
        {
            var dzien = miesiac.AddDays(i);
            if (start is { } s && dzien < s)
            {
                continue;
            }

            var w = warianty
                .Where(x => x.RodzajUlgi is null || stan.Ulgi.Any(u => u.Rodzaj == x.RodzajUlgi && Obejmuje(u, x, dzien)))
                .MaxBy(x => x.Priorytet)!;
            if (!w.PodlegaUbezpieczeniom)
            {
                bezUbezpieczen = w;
                continue;
            }

            dni++;
            wariant = wariant is null || w.Priorytet > wariant.Priorytet ? w : wariant;
        }

        return new PrzebiegMiesiacaZus(wariant ?? bezUbezpieczen ?? warianty.First(x => x.RodzajUlgi is null), dni, dniMiesiaca);
    }

    private static PrzebiegMiesiacaZus PrzebiegWariantu(Stan stan, DateOnly miesiac, IWariantSkladekSpolecznych wariant)
    {
        var dni = MiesiacZus.Dni(miesiac);
        var przedStartem = stan.Firma?.DataRozpoczeciaDzialalnosci is { } s && s > miesiac ? s.DayNumber - miesiac.DayNumber : 0;
        return new(wariant, wariant.PodlegaUbezpieczeniom ? Math.Max(dni - przedStartem, 0) : 0, dni);
    }

    /// <summary>Ulga trwająca dłużej, niż pozwalają zasady, tylko ostrzega — początek ulgi mógł być przed ewidencją w systemie.</summary>
    private static void SprawdzCzasUlgi(Stan stan, IWariantSkladekSpolecznych wariant, DateOnly miesiac, ZasadySkladekZus zasady, List<string> ostrzezenia)
    {
        var okresyUlgi = stan.Ulgi.Where(u => u.Rodzaj == wariant.RodzajUlgi && u.Od <= miesiac.AddMonths(1).AddDays(-1)).ToList();
        if (okresyUlgi.Count == 0)
        {
            return;
        }

        var miesiace = okresyUlgi.SelectMany(u => Miesiace(u, miesiac)).Distinct().ToList();
        var przekroczona = wariant switch
        {
            // Sześć miesięcy od dnia podjęcia: rozpoczęcie w trakcie miesiąca daje dodatkowy, niepełny miesiąc.
            UlgaNaStartZus => okresyUlgi.Max(u => u.Od.AddMonths(zasady.MiesiaceUlgiNaStart)) <= miesiac,
            PreferencyjnyZus => miesiace.Count > zasady.MiesiacePreferencyjne,
            MalyZusPlus => miesiace.Count(m => m > miesiac.AddMonths(-zasady.MalyZusPlus.OkresMiesiecy)) > zasady.MalyZusPlus.MaksMiesiecy,
            WakacjeSkladkowe => miesiace.Count(m => m.Year == miesiac.Year) > 1,
            _ => false,
        };
        if (przekroczona)
        {
            ostrzezenia.Add("zus.ostrzezenie.ulga_za_dlugo");
        }
    }

    private static IEnumerable<DateOnly> Miesiace(UlgaFirmy ulga, DateOnly doMiesiaca)
    {
        for (var m = MiesiacZus.Poczatek(ulga.Od); m <= doMiesiaca && (ulga.Do is null || m <= ulga.Do); m = m.AddMonths(1))
        {
            yield return m;
        }
    }

    private async Task<Result<WynikSkladkiZdrowotnej>> ZdrowotnaAsync(Stan stan, DateOnly miesiac, string forma, List<string> ostrzezenia, CancellationToken ct)
    {
        if (Zawieszony(stan, miesiac))
        {
            return WynikSkladkiZdrowotnej.Brak;
        }

        var strategia = Strategia(forma);
        var zasady = await ZasadyZdrowotnejAsync(strategia, miesiac, ct).ConfigureAwait(false);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        if (strategia.OdPrzychodu)
        {
            if (Ustawienie(stan, miesiac) is { Dane: { ZdrowotnaWgPoprzedniegoRoku: true, PrzychodPoprzedniegoRoku: { } przychod } } u && u.ObowiazujeOd.Year == miesiac.Year)
            {
                return strategia.Miesieczna(przychod, zasady.Value);
            }

            await OstrzezEwidencjaAsync(miesiac.Year, miesiac.Month, ostrzezenia, ct).ConfigureAwait(false);
            return strategia.Miesieczna((await WynikRokuAsync(stan, miesiac.Year, ct).ConfigureAwait(false)).PrzychodOdPoczatku(miesiac.Month), zasady.Value);
        }

        // Składka za miesiąc liczona od dochodu z miesiąca poprzedniego; pierwszy miesiąc działalności nie ma dochodu — obowiązuje podstawa minimalna.
        var zrodlo = miesiac.AddMonths(-1);
        if (PierwszyMiesiac(stan) is { } pierwszy && zrodlo >= pierwszy
            && (await okresy.GetAsync(zrodlo.Year, zrodlo.Month, ct).ConfigureAwait(false))?.Status is null or StatusOkresuKpir.Otwarty)
        {
            ostrzezenia.Add("zus.ostrzezenie.kpir_otwarty");
        }

        var wynik = await WynikRokuAsync(stan, zrodlo.Year, ct).ConfigureAwait(false);
        return strategia.Miesieczna(wynik.DochodMiesiaca(zrodlo.Month), zasady.Value);
    }

    private async Task OstrzezEwidencjaAsync(int rok, int doMiesiaca, List<string> ostrzezenia, CancellationToken ct)
    {
        foreach (var e in ewidencje)
        {
            var pierwszy = PierwszyMiesiac(await StanAsync(ct).ConfigureAwait(false)) is { } p && p.Year == rok ? p.Month : 1;
            var zamkniete = (await e.RokAsync(rok, ct).ConfigureAwait(false)).Zamkniete;
            if (Enumerable.Range(pierwszy, Math.Max(doMiesiaca - pierwszy + 1, 0)).Any(m => !zamkniete.Contains(m)))
            {
                ostrzezenia.Add("zus.ostrzezenie.ewidencja_otwarta");
            }

            return;
        }

        ostrzezenia.Add("zus.ostrzezenie.przychod_ryczaltu");
    }

    private async Task<Result<ZasadyZdrowotnej>> ZasadyZdrowotnejAsync(ISkladkaZdrowotnaStrategy strategia, DateOnly dzien, CancellationToken ct)
    {
        var zestaw = await reguly.ForAsync(dzien, ct).ConfigureAwait(false);
        if (strategia.OdPrzychodu)
        {
            var ryczalt = zestaw.Get(ZusRuleKeys.ZdrowotnaRyczalt);
            return ryczalt.IsFailure ? ryczalt.Error : new ZasadyZdrowotnej(null, ryczalt.Value);
        }

        var dochod = zestaw.Get(ZusRuleKeys.Zdrowotna);
        return dochod.IsFailure ? dochod.Error : new ZasadyZdrowotnej(dochod.Value, null);
    }

    internal sealed record SkladkiRoku(decimal Spoleczne, decimal Fundusze, int Miesiace, IReadOnlyList<string> Ostrzezenia);

    /// <summary>
    /// Składki społeczne za rok do symulacji: z <paramref name="kodWariantu"/> przyjmuje jeden wariant przez cały rok, bez niego — zatwierdzone miesiące i ulgi firmy.
    /// Nie wymaga formy opodatkowania ani daty rozpoczęcia ewidencji.
    /// </summary>
    internal async Task<Result<SkladkiRoku>> SkladkiRokuAsync(int rok, string? kodWariantu, CancellationToken ct)
    {
        var stan = await StanAsync(ct).ConfigureAwait(false);
        var start = stan.Firma?.DataRozpoczeciaDzialalnosci;
        if (start?.Year > rok)
        {
            return PrzedDzialalnoscia;
        }

        var ostrzezenia = new List<string>();
        var pierwszy = start?.Year == rok ? start.Value.Month : 1;
        decimal spoleczne = 0m, funduszeRazem = 0m, podstawy = 0m;
        for (var i = pierwszy; i <= 12; i++)
        {
            var miesiac = new DateOnly(rok, i, 1);
            SkladkiSpoleczne s;
            if (kodWariantu is null && stan.Skladki.LastOrDefault(x => x.Miesiac == miesiac) is { } zatwierdzone)
            {
                s = zatwierdzone.Kwoty.Spoleczne;
            }
            else
            {
                var zasady = await ZasadySpolecznychAsync(miesiac, ostrzezenia, ct).ConfigureAwait(false);
                if (zasady.IsFailure)
                {
                    return zasady.Error;
                }

                var (z, kwoty, fundusze) = zasady.Value;
                s = (await SpoleczneAsync(stan, miesiac, podstawy, z, kwoty, fundusze, ostrzezenia, ct, kodWariantu).ConfigureAwait(false)).Skladki;
            }

            podstawy += s.Podstawa;
            spoleczne += s.Razem;
            funduszeRazem += s.Fundusze;
        }

        return new SkladkiRoku(spoleczne, funduszeRazem, 13 - pierwszy, [.. ostrzezenia.Distinct()]);
    }

    internal sealed record PrognozaRoku(decimal Przychod, decimal Koszty, int MiesiaceKsiegi, int MiesiaceDzialalnosci);

    /// <summary>Przychód i koszty roku z pełnych miesięcy księgi, proporcjonalnie do końca roku; <c>null</c>, gdy nie ma jeszcze pełnego miesiąca z zapisami.</summary>
    internal async Task<PrognozaRoku?> PrognozaRokuAsync(int rok, DateOnly dzis, CancellationToken ct)
    {
        var stan = await StanAsync(ct).ConfigureAwait(false);
        if (PierwszyMiesiac(stan) is not { } ewidencja || ewidencja.Year > rok)
        {
            return null;
        }

        // Stan początkowy roku obejmuje miesiące sprzed ewidencji w systemie.
        var start = stan.Firma!.DataRozpoczeciaDzialalnosci is { } d && d.Year == rok ? d.Month : 1;
        var pierwszy = stan.StanyPoczatkowe.Any(s => s.Rok == rok) || ewidencja.Year < rok ? start : ewidencja.Month;
        var ostatni = dzis.Year > rok ? 12 : dzis.Year < rok ? 0 : dzis.AddDays(1).Month == dzis.Month ? dzis.Month - 1 : dzis.Month;
        if (ostatni < pierwszy)
        {
            return null;
        }

        var miesiace = (await WynikRokuAsync(stan, rok, ct).ConfigureAwait(false)).Miesiace.Take(ostatni).ToList();
        // Miesiące KPiR i ewidencji przychodów się uzupełniają; stan początkowy jest w obu kwotach stycznia, więc liczy się raz.
        var przychod = miesiace.Sum(m => m.Przychod + m.PrzychodRyczaltu) - (stan.StanyPoczatkowe.FirstOrDefault(s => s.Rok == rok)?.Wartosci.PrzychodNarastajaco ?? 0m);
        var koszty = miesiace.Sum(m => m.Koszty);
        if (przychod == 0m && koszty == 0m)
        {
            return null;
        }

        // Składki społeczne zaliczone do kosztów symulacja dolicza osobno.
        koszty -= stan.Platnosci
            .Where(p => p.Data.Year == rok && p.Data.Month <= ostatni && Ustawienie(stan, new DateOnly(rok, p.Data.Month, 1))?.Dane.SkladkiWKosztach == true).Sum(p => p.Spoleczne);
        var n = ostatni - pierwszy + 1;
        var wszystkie = 13 - start;
        decimal Rocznie(decimal kwota) => Math.Max(KwotaZus.Grosze(kwota * wszystkie / n), 0m);
        return new PrognozaRoku(Rocznie(przychod), Rocznie(koszty), n, wszystkie);
    }

    private async Task<Result<(ZasadySkladekZus Zasady, KwotyRoczneZus Kwoty, FunduszeZus Fundusze)>> ZasadySpolecznychAsync(DateOnly miesiac, List<string> ostrzezenia, CancellationToken ct)
    {
        var zestaw = await reguly.ForAsync(miesiac, ct).ConfigureAwait(false);
        var zasady = zestaw.Get(ZusRuleKeys.Zasady);
        var kwoty = zestaw.Get(ZusRuleKeys.Kwoty);
        var fundusze = zestaw.Get(ZusRuleKeys.Fundusze);
        if (fundusze.IsFailure)
        {
            // Stopy funduszy ogłasza coroczna ustawa budżetowa, zwykle w styczniu — do tego czasu prognoza wg ostatnich znanych, bez możliwości zatwierdzenia.
            fundusze = (await reguly.ForAsync(new DateOnly(miesiac.Year - 1, 12, 31), ct).ConfigureAwait(false)).Get(ZusRuleKeys.Fundusze);
            ostrzezenia.Add(FunduszeNieogloszone);
        }

        return zasady.IsFailure ? zasady.Error : kwoty.IsFailure ? kwoty.Error : fundusze.IsFailure ? fundusze.Error : (zasady.Value, kwoty.Value, fundusze.Value);
    }

    /// <summary>Wynik roku miesiącami — wspólna podstawa składki zdrowotnej i zaliczek na podatek dochodowy.</summary>
    internal async Task<WynikRokuZus> WynikRokuAsync(int rok, CancellationToken ct) => await WynikRokuAsync(await StanAsync(ct).ConfigureAwait(false), rok, ct).ConfigureAwait(false);

    /// <summary>Przychody i koszty z księgi oraz składki społeczne wg dnia wpłaty; wartości ze stanu początkowego trafiają do stycznia (liczą się narastająco).</summary>
    private async Task<WynikRokuZus> WynikRokuAsync(Stan stan, int rok, CancellationToken ct)
    {
        if (_lata.TryGetValue(rok, out var gotowy))
        {
            return gotowy;
        }

        var zapisy = await wpisy.ZaksiegowaneAsync(rok, 12, ct).ConfigureAwait(false);
        var pola = zapisy.Count == 0 ? null : await PolaAsync(rok, ct).ConfigureAwait(false);
        var poczatek = stan.StanyPoczatkowe.FirstOrDefault(s => s.Rok == rok)?.Wartosci;
        var ryczalt = new decimal[12];
        var ryczaltZawieszenia = new decimal[12];
        foreach (var e in ewidencje)
        {
            var ewidencja = await e.RokAsync(rok, ct).ConfigureAwait(false);
            var kwoty = ewidencja.Miesiace;
            foreach (var d in ewidencja.Dni.Where(d => ZawieszenieDzialalnosci.Dzien(stan.Ulgi, d.Dzien)))
            {
                ryczaltZawieszenia[d.Miesiac - 1] += d.Kwota;
            }

            for (var i = 0; i < ryczalt.Length; i++)
            {
                ryczalt[i] += kwoty[i];
            }
        }

        var miesiace = new List<WynikMiesiacaZus>(12);
        for (var i = 1; i <= 12; i++)
        {
            var wMiesiacu = zapisy.Where(z => z.Miesiac == i).ToList();
            decimal Suma(string pole) => wMiesiacu.Sum(z => z.Kwoty.GetValueOrDefault(pole));
            decimal Dochod(WpisKpir z) => z.Kwoty.GetValueOrDefault(pola!.PolePrzychodu) - z.Kwoty.GetValueOrDefault(pola.PoleZakupuTowarow)
                - z.Kwoty.GetValueOrDefault(pola.PoleKosztowUbocznych) - z.Kwoty.GetValueOrDefault(pola.PoleWydatkow);
            // Przy ryczałcie nie ma kosztów, więc zapłacone składki zawsze zmniejszają przychód.
            var skladki = Ustawienie(stan, new DateOnly(rok, i, 1))?.Dane.SkladkiWKosztach == true && Forma(stan, new DateOnly(rok, i, 1)) != StawkiRyczaltu.Forma
                ? 0m
                : stan.Platnosci.Where(p => p.Data.Year == rok && p.Data.Month == i).Sum(p => p.Spoleczne);
            miesiace.Add(new WynikMiesiacaZus(
                (pola is null ? 0m : Suma(pola.PolePrzychodu)) + (i == 1 ? poczatek?.PrzychodNarastajaco ?? 0m : 0m),
                (pola is null ? 0m : Suma(pola.PoleZakupuTowarow) + Suma(pola.PoleKosztowUbocznych) + Suma(pola.PoleWydatkow)) + (i == 1 ? poczatek?.KosztyNarastajaco ?? 0m : 0m),
                skladki + (i == 1 ? poczatek?.SkladkiSpoleczneZaplacone ?? 0m : 0m),
                ryczalt[i - 1] + (i == 1 ? poczatek?.PrzychodNarastajaco ?? 0m : 0m))
            {
                DochodZawieszenia = wMiesiacu.Where(z => ZawieszenieDzialalnosci.Dzien(stan.Ulgi, z.DataZdarzenia)).Sum(Dochod),
                PrzychodRyczaltuZawieszenia = ryczaltZawieszenia[i - 1],
            });
        }

        return _lata[rok] = new WynikRokuZus(rok, miesiace);
    }

    private async Task<RozliczenieRoczneKpir> PolaAsync(int rok, CancellationToken ct)
    {
        var r = await RozliczenieRoczneKpirSupport.RegulyAsync(reguly, rok, ct).ConfigureAwait(false);
        return r.IsSuccess ? r.Value.Regula : throw new InvalidOperationException($"Brak zasad rozliczenia księgi za {rok}: {r.Error.Code}");
    }

    /// <summary>Dane do Małego ZUS Plus: wpisane w ustawieniach tego roku albo z księgi poprzedniego roku.</summary>
    private async Task<DaneRokuPoprzedniegoZus?> PoprzedniRokAsync(Stan stan, DateOnly miesiac, CancellationToken ct)
    {
        if (Ustawienie(stan, miesiac) is { } u && u.ObowiazujeOd.Year == miesiac.Year
            && u.Dane is { PrzychodPoprzedniegoRoku: { } przychod, DochodPoprzedniegoRoku: { } dochod, DniPoprzedniegoRoku: { } dni })
        {
            return new(przychod, dochod, dni);
        }

        var rok = miesiac.Year - 1;
        if (stan.Ulgi.Any(u => u.Rodzaj == ZawieszenieDzialalnosci.Rodzaj && u.Nakladasie(new DateOnly(rok, 1, 1), new DateOnly(rok, 12, 31))))
        {
            // Rok z zawieszeniem: liczba dni prowadzenia działalności i dochód wymagają decyzji użytkownika — podaje je w ustawieniach.
            return null;
        }

        var ksiega = await RozliczenieRoczneKpirSupport.DochodAsync(wpisy, spisy, reguly, rok, 0m, ct).ConfigureAwait(false);
        if (ksiega.IsFailure || ksiega.Value.LiczbaZapisow == 0)
        {
            return null;
        }

        var poczatek = stan.StanyPoczatkowe.FirstOrDefault(s => s.Rok == rok)?.Wartosci;
        var start = stan.Firma?.DataRozpoczeciaDzialalnosci is { } d && d.Year == rok ? d : new DateOnly(rok, 1, 1);
        if (poczatek is null && stan.Firma?.DataRozpoczeciaEwidencji > start)
        {
            // Księga nie obejmuje całego okresu działalności w poprzednim roku — nie zgadujemy.
            return null;
        }

        // Składki zaliczone do kosztów powiększają dochód (art. 18c ust. 4a).
        var wKosztach = Ustawienie(stan, new DateOnly(rok, 12, 1))?.Dane.SkladkiWKosztach == true ? stan.Platnosci.Where(p => p.Data.Year == rok).Sum(p => p.Spoleczne) : 0m;
        return new(
            ksiega.Value.Przychod + (poczatek?.PrzychodNarastajaco ?? 0m),
            ksiega.Value.Dochod + (poczatek?.PrzychodNarastajaco ?? 0m) - (poczatek?.KosztyNarastajaco ?? 0m) + wKosztach,
            new DateOnly(rok, 12, 31).DayNumber - start.DayNumber + 1);
    }
}
