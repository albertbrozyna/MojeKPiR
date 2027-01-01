using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Zus;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Pit;

public interface IPitRepository
{
    void Add(ZaliczkaPit zaliczka);

    void Add(WplataPit wplata);

    void Remove(WplataPit wplata);

    void Add(OdliczeniePit odliczenie);

    void Remove(OdliczeniePit odliczenie);

    /// <summary>Zatwierdzone wersje zaliczek roku, rosnąco wg okresu i wersji.</summary>
    Task<IReadOnlyList<ZaliczkaPit>> ZaliczkiAsync(int rok, CancellationToken cancellationToken);

    /// <summary>Najpóźniejszy rok z zatwierdzoną zaliczką.</summary>
    Task<int?> OstatniRokZaliczekAsync(CancellationToken cancellationToken);

    /// <summary>Wszystkie wpłaty (najwyżej kilkanaście rocznie), rosnąco wg daty.</summary>
    Task<IReadOnlyList<WplataPit>> WplatyAsync(CancellationToken cancellationToken);

    /// <summary>Wszystkie odliczenia firmy, rosnąco wg roku.</summary>
    Task<IReadOnlyList<OdliczeniePit>> OdliczeniaAsync(CancellationToken cancellationToken);
}

/// <summary>Wyliczenie zaliczek i podatku rocznego na bieżąco: księga, składki ZUS wg dnia wpłaty, odliczenia i zasady z danych reguł.</summary>
public sealed class LiczeniePit(
    IPitRepository pit, LiczenieZus zus, IWpisKpirRepository wpisy, ISpisZNaturyRepository spisy, IOkresKpirRepository okresy, IRuleSetResolver reguly,
    IEnumerable<IFormaPodatkuPit> formy, IEnumerable<IRodzajOdliczeniaPit> rodzaje, DniWolneKatalog dniWolne)
{
    public static readonly Error BrakFormy = Error.BusinessRule("pit.brak_formy", "Ustaw w danych firmy formę opodatkowania — zależy od niej podatek.");

    public static readonly Error FormaNieobslugiwana = Error.BusinessRule("pit.forma_nieobslugiwana", "Zaliczki są liczone dla skali i podatku liniowego. Ryczałt rozliczysz na ekranie „Ryczałt”.");

    public static readonly Error PrzedDzialalnoscia = Error.BusinessRule("pit.przed_dzialalnoscia", "W tym okresie firma jeszcze nie prowadziła działalności albo ewidencji w systemie.");

    public static readonly Error OkresZawieszenia = Error.BusinessRule("pit.okres_zawieszenia", "Działalność była zawieszona przez cały ten okres — nie ma zaliczki do zatwierdzenia.");

    public static readonly Error BladOkresu = Error.Validation("pit.okres", "Okres w postaci RRRR-MM albo RRRR-Qn, zgodnie z okresem zaliczek firmy.");

    private IReadOnlyList<OdliczeniePit>? _odliczenia;

    internal sealed record Zaliczka(
        OkresPodatkowy Okres, KwotyPit Kwoty, decimal Poprzednie, DateOnly Termin, IReadOnlyList<ZaliczkaPit> Wersje, decimal Zaplacono, IReadOnlyList<string> Ostrzezenia,
        bool Zawieszenie = false)
    {
        public decimal DoZaplaty => Zawieszenie ? 0m : ZaliczkaPit.DoZaplaty(Kwoty, Poprzednie);
    }

    internal sealed record RokPit(
        KwotyPit Kwoty, decimal RemanentPoczatkowy, decimal RemanentKoncowy, decimal Zaliczki, decimal Wplacono, DateOnly Termin, IReadOnlyList<string> Ostrzezenia);

    private sealed record Kontekst(IFormaPodatkuPit Forma, ZasadyPit Zasady, TerminyPit Terminy, DateOnly Pierwszy, StanPoczatkowy? Stan, RodzajOkresu Okresy);

    private sealed record Remanenty(decimal Poczatkowy, decimal Koncowy, bool BrakKoncowego);

    /// <summary>Okresy roku od pierwszego miesiąca ewidencji do okresu zawierającego <paramref name="doDnia"/>; każda zaliczka zależy od wcześniejszych.</summary>
    internal async Task<Result<IReadOnlyList<Zaliczka>>> ZaliczkiAsync(int rok, DateOnly doDnia, CancellationToken ct)
    {
        var kontekst = await KontekstAsync(rok, ct).ConfigureAwait(false);
        if (kontekst.IsFailure)
        {
            return kontekst.Error;
        }

        var k = kontekst.Value;
        var firma = await zus.StanAsync(ct).ConfigureAwait(false);
        var zatwierdzone = await pit.ZaliczkiAsync(rok, ct).ConfigureAwait(false);
        var wplaty = await pit.WplatyAsync(ct).ConfigureAwait(false);
        var wynik = new List<Zaliczka>();
        var poprzednie = k.Stan?.Wartosci.ZaliczkiPitZaplacone ?? 0m;
        var start = k.Pierwszy.Year == rok ? k.Pierwszy : new DateOnly(rok, 1, 1);
        for (var okres = OkresPodatkowy.Dla(start, k.Okresy); okres.Rok == rok && okres.Poczatek <= doDnia; okres = okres.Nastepny())
        {
            var ostrzezenia = new List<string>();

            // Za ostatni okres dochód uwzględnia różnicę remanentów, gdy spis na koniec roku jest już zatwierdzony (art. 44 ust. 2, art. 24 ust. 2).
            Remanenty? r = null;
            if (okres.Koniec.Month == 12)
            {
                var remanenty = await RemanentyAsync(rok, k.Stan, ct).ConfigureAwait(false);
                if (remanenty.IsFailure)
                {
                    return remanenty.Error;
                }

                r = remanenty.Value;
            }

            if (r is { BrakKoncowego: true, Poczatkowy: not 0m })
            {
                ostrzezenia.Add("pit.ostrzezenie.brak_spisu");
            }

            var kwoty = await KwotyAsync(k, rok, okres.Koniec.Month, r is { BrakKoncowego: false } ? r.Koncowy - r.Poczatkowy : 0m, roczne: false, ct).ConfigureAwait(false);
            for (var m = okres.Poczatek; m <= okres.Koniec; m = m.AddMonths(1))
            {
                if (m >= k.Pierwszy && (await okresy.GetAsync(m.Year, m.Month, ct).ConfigureAwait(false))?.Status is null or StatusOkresuKpir.Otwarty)
                {
                    ostrzezenia.Add("pit.ostrzezenie.kpir_otwarty");
                    break;
                }
            }

            var kod = okres.ToString();
            var wersje = zatwierdzone.Where(z => z.Okres == kod).ToList();
            var nastepny = okres.Koniec.AddDays(1);

            // Za okres objęty zawieszeniem nie ma zaliczki; dochód z tego czasu wchodzi narastająco do pierwszej zaliczki po wznowieniu (art. 44 ust. 10 i 13).
            var zawieszony = wersje.Count == 0 && ZawieszenieDzialalnosci.CalyOkres(firma.Ulgi, okres.Poczatek, okres.Koniec);
            if (zawieszony)
            {
                ostrzezenia.Add("pit.ostrzezenie.zawieszenie");
            }

            var z = new Zaliczka(
                okres, kwoty, poprzednie, Przesun(new DateOnly(nastepny.Year, nastepny.Month, k.Terminy.DzienZaliczki)), wersje, wplaty.Where(w => w.Okres == kod).Sum(w => w.Kwota), ostrzezenia,
                zawieszony);
            wynik.Add(z);
            poprzednie += wersje.Count > 0 ? wersje[^1].Zaliczka : z.DoZaplaty;
        }

        return wynik;
    }

    internal async Task<Result<Zaliczka>> ZaliczkaAsync(string? kod, CancellationToken ct)
    {
        if (Parsuj(kod) is not { Rodzaj: not RodzajOkresu.Rok } okres)
        {
            return BladOkresu;
        }

        var rok = await ZaliczkiAsync(okres.Rok, okres.Koniec, ct).ConfigureAwait(false);
        return rok.IsFailure ? rok.Error : rok.Value.LastOrDefault(z => z.Okres == okres) is { } z ? z : rok.Value.Any(x => x.Okres.Rodzaj != okres.Rodzaj) ? BladOkresu : PrzedDzialalnoscia;
    }

    internal async Task<Result<RokPit>> RokAsync(int rok, DateOnly dzis, CancellationToken ct)
    {
        var kontekst = await KontekstAsync(rok, ct).ConfigureAwait(false);
        if (kontekst.IsFailure)
        {
            return kontekst.Error;
        }

        var k = kontekst.Value;
        var remanenty = await RemanentyAsync(rok, k.Stan, ct).ConfigureAwait(false);
        if (remanenty.IsFailure)
        {
            return remanenty.Error;
        }

        var r = remanenty.Value;
        var ostrzezenia = new List<string>();
        if (dzis <= new DateOnly(rok, 12, 31))
        {
            ostrzezenia.Add("pit.ostrzezenie.rok_w_toku");
        }

        if (r is { BrakKoncowego: true, Poczatkowy: not 0m })
        {
            ostrzezenia.Add("pit.ostrzezenie.brak_spisu");
        }

        var kwoty = await KwotyAsync(k, rok, 12, r.BrakKoncowego ? 0m : r.Koncowy - r.Poczatkowy, roczne: true, ct).ConfigureAwait(false);
        var zaliczki = await ZaliczkiAsync(rok, dzis, ct).ConfigureAwait(false);
        if (zaliczki.IsFailure)
        {
            return zaliczki.Error;
        }

        var poczatkowe = k.Stan?.Wartosci.ZaliczkiPitZaplacone ?? 0m;
        var wplacono = poczatkowe + (await pit.WplatyAsync(ct).ConfigureAwait(false)).Where(w => w.Rok == rok).Sum(w => w.Kwota);
        var nalezne = poczatkowe + zaliczki.Value.Sum(z => z.Wersje.Count > 0 ? z.Wersje[^1].Zaliczka : z.DoZaplaty);
        return new RokPit(
            kwoty, r.Poczatkowy, r.Koncowy, nalezne, wplacono, Przesun(new DateOnly(rok + 1, k.Terminy.MiesiacZeznania, k.Terminy.DzienZeznania)), ostrzezenia);
    }

    /// <summary>Termin zeznania za rok; <c>null</c>, gdy firma nie rozlicza w nim podatku wg skali ani liniowo.</summary>
    internal async Task<DateOnly?> TerminZeznaniaAsync(int rok, CancellationToken ct)
    {
        var k = await KontekstAsync(rok, ct).ConfigureAwait(false);
        return k.IsFailure ? null : Przesun(new DateOnly(rok + 1, k.Value.Terminy.MiesiacZeznania, k.Value.Terminy.DzienZeznania));
    }

    /// <summary>Straty możliwe do odliczenia: ze stanu początkowego i z lat prowadzonych w systemie (nadwyżka kosztów nad przychodami w całym roku).</summary>
    internal async Task<Result<IReadOnlyList<StrataPit>>> StratyAsync(int rok, CancellationToken ct)
    {
        var stan = await zus.StanAsync(ct).ConfigureAwait(false);
        var straty = stan.StanyPoczatkowe.OrderBy(s => s.Rok).SelectMany(s => s.Wartosci.Straty).GroupBy(s => s.Rok).ToDictionary(g => g.Key, g => (g.Last().Kwota, g.Last().Odliczono));
        if (LiczenieZus.PierwszyMiesiac(stan) is { } pierwszy)
        {
            for (var r = pierwszy.Year; r < rok; r++)
            {
                if (straty.ContainsKey(r))
                {
                    continue;
                }

                var poczatek = stan.StanyPoczatkowe.FirstOrDefault(s => s.Rok == r);
                var remanenty = await RemanentyAsync(r, poczatek, ct).ConfigureAwait(false);
                if (remanenty.IsFailure)
                {
                    // Brak wzoru księgi na ten rok — nie mogło być w nim zapisów ani straty.
                    continue;
                }

                var wynik = await zus.WynikRokuAsync(r, ct).ConfigureAwait(false);
                var dochod = wynik.Miesiace.Sum(m => m.Przychod - m.Koszty) + (remanenty.Value.BrakKoncowego ? 0m : remanenty.Value.Koncowy - remanenty.Value.Poczatkowy);
                if (dochod < 0m)
                {
                    straty[r] = (-dochod, 0m);
                }
            }
        }

        var odliczenia = (await OdliczeniaAsync(ct).ConfigureAwait(false)).Where(o => o.RokStraty is not null).ToLookup(o => o.RokStraty!.Value);
        return straty.OrderBy(s => s.Key)
            .Select(s => new StrataPit(s.Key, s.Value.Kwota, s.Value.Odliczono, odliczenia[s.Key].GroupBy(o => o.Rok).ToDictionary(g => g.Key, g => g.Sum(o => o.Kwota)))).ToList();
    }

    internal async Task<string?> FormaAsync(int rok, CancellationToken ct) =>
        (await zus.StanAsync(ct).ConfigureAwait(false)).Firma?.NaDzien(RodzajUstawienia.FormaOpodatkowania, new DateOnly(rok, 12, 31))?.Wartosc;

    internal static OkresPodatkowy? Parsuj(string? kod)
    {
        if (kod is null || kod.Length < 4 || !int.TryParse(kod.AsSpan(0, 4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var rok) || rok is < 2000 or > 2200)
        {
            return null;
        }

        var okres = kod.Length switch
        {
            4 => OkresPodatkowy.Roczny(rok),
            7 when kod[4] == '-' && kod[5] == 'Q' && char.IsAsciiDigit(kod[6]) => OkresPodatkowy.Kwartalny(rok, kod[6] - '0'),
            7 when kod[4] == '-' && char.IsAsciiDigit(kod[5]) && char.IsAsciiDigit(kod[6]) => OkresPodatkowy.Miesieczny(rok, ((kod[5] - '0') * 10) + kod[6] - '0'),
            _ => BladOkresu,
        };
        return okres.IsSuccess ? okres.Value : null;
    }

    private async Task<IReadOnlyList<OdliczeniePit>> OdliczeniaAsync(CancellationToken ct) => _odliczenia ??= await pit.OdliczeniaAsync(ct).ConfigureAwait(false);

    private DateOnly Przesun(DateOnly dzien) => DzienRoboczy.Przesun(dzien, PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny);

    private async Task<Result<Kontekst>> KontekstAsync(int rok, CancellationToken ct)
    {
        var stan = await zus.StanAsync(ct).ConfigureAwait(false);
        if (LiczenieZus.PierwszyMiesiac(stan) is not { } pierwszy || pierwszy.Year > rok)
        {
            return PrzedDzialalnoscia;
        }

        if (await FormaAsync(rok, ct).ConfigureAwait(false) is not { } kod)
        {
            return BrakFormy;
        }

        if (formy.FirstOrDefault(f => f.Forma == kod) is not { } forma)
        {
            return FormaNieobslugiwana;
        }

        var zestaw = await reguly.ForAsync(new DateOnly(rok, 12, 31), ct).ConfigureAwait(false);
        var skala = zestaw.Get(PitRuleKeys.Skala);
        var liniowy = zestaw.Get(PitRuleKeys.Liniowy);
        var terminy = zestaw.Get(PitRuleKeys.Terminy);
        var limit = zestaw.Get(PitRuleKeys.LimitZdrowotnej);
        if (skala.IsFailure || liniowy.IsFailure || terminy.IsFailure || (forma.OdliczaZdrowotna && limit.IsFailure))
        {
            return skala.IsFailure ? skala.Error : liniowy.IsFailure ? liniowy.Error : terminy.IsFailure ? terminy.Error : limit.Error;
        }

        // Sposób wpłacania zaliczek dotyczy całego roku (art. 44 ust. 3g–3i).
        var poczatekRoku = pierwszy.Year == rok ? pierwszy.AddMonths(1).AddDays(-1) : new DateOnly(rok, 1, 1);
        var kwartalne = stan.Firma!.NaDzien(RodzajUstawienia.OkresZaliczekPit, poczatekRoku)?.Wartosc == "Kwartalny";
        return new Kontekst(
            forma, new ZasadyPit(skala.Value, liniowy.Value, limit.IsSuccess ? limit.Value : null), terminy.Value, pierwszy, stan.StanyPoczatkowe.FirstOrDefault(s => s.Rok == rok),
            kwartalne ? RodzajOkresu.Kwartal : RodzajOkresu.Miesiac);
    }

    /// <summary><paramref name="roznicaRemanentow"/> dodatnia zmniejsza koszty (remanent końcowy wyższy od początkowego).</summary>
    private async Task<KwotyPit> KwotyAsync(Kontekst k, int rok, int doMiesiaca, decimal roznicaRemanentow, bool roczne, CancellationToken ct)
    {
        var wynik = await zus.WynikRokuAsync(rok, ct).ConfigureAwait(false);
        var stan = await zus.StanAsync(ct).ConfigureAwait(false);
        var miesiace = wynik.Miesiace.Take(doMiesiaca).ToList();
        var zdrowotna = (k.Stan?.Wartosci.SkladkiZdrowotneZaplacone ?? 0m) + stan.Platnosci.Where(p => p.Data.Year == rok && p.Data.Month <= doMiesiaca).Sum(p => p.Zdrowotna);
        decimal straty = 0m, odDochodu = 0m, odPodatku = 0m;
        foreach (var o in (await OdliczeniaAsync(ct).ConfigureAwait(false)).Where(o => o.Rok == rok))
        {
            if (rodzaje.FirstOrDefault(r => r.Kod == o.Rodzaj) is not { } rodzaj || !rodzaj.Dozwolone(k.Forma.Forma)
                || (!roczne && (rodzaj.TylkoRoczne(k.Forma.Forma) || o.OdMiesiaca is null || o.OdMiesiaca > doMiesiaca)))
            {
                continue;
            }

            if (rodzaj.DotyczyStraty)
            {
                straty += o.Kwota;
            }
            else if (rodzaj.OdPodatku)
            {
                odPodatku += o.Kwota;
            }
            else
            {
                odDochodu += o.Kwota;
            }
        }

        return KwotyPit.Oblicz(
            k.Forma,
            new DanePit(miesiace.Sum(m => m.Przychod), miesiace.Sum(m => m.Koszty) - roznicaRemanentow, straty, miesiace.Sum(m => m.SkladkiSpoleczne), zdrowotna, odDochodu, odPodatku),
            k.Zasady);
    }

    private async Task<Result<Remanenty>> RemanentyAsync(int rok, StanPoczatkowy? stan, CancellationToken ct)
    {
        var d = await RozliczenieRoczneKpirSupport.DochodAsync(wpisy, spisy, reguly, rok, 0m, ct).ConfigureAwait(false);
        return d.IsFailure
            ? d.Error
            : new Remanenty(d.Value.BrakSpisuPoczatkowego ? stan?.Wartosci.RemanentPoczatkowy ?? 0m : d.Value.RemanentPoczatkowy.Wartosc, d.Value.RemanentKoncowy.Wartosc, d.Value.BrakSpisuKoncowego);
    }
}
