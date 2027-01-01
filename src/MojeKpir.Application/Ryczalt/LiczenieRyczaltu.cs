using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Zus;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ryczalt;

public interface IRyczaltRepository
{
    void Add(RyczaltOkresu ryczalt);

    /// <summary>Zatwierdzone wersje roku, rosnąco wg okresu i wersji.</summary>
    Task<IReadOnlyList<RyczaltOkresu>> ZatwierdzoneAsync(int rok, CancellationToken cancellationToken);

    /// <summary>Najpóźniejszy rok z zatwierdzonym ryczałtem albo zamkniętym miesiącem ewidencji.</summary>
    Task<int?> OstatniRozliczonyRokAsync(CancellationToken cancellationToken);
}

/// <summary>Ryczałt za okres i za rok liczony na bieżąco: zaksięgowane przychody wg stawek, zapłacone składki ZUS, straty i odliczenia, zasady z danych reguł.</summary>
public sealed class LiczenieRyczaltu(
    IRyczaltRepository ryczalt, IEwidencjaPrzychodowRepository ewidencja, KsiegowanieEwidencji ksiegowanie, LiczenieZus zus, IPitRepository pit, IRuleSetResolver reguly,
    IEnumerable<IRodzajOdliczeniaPit> rodzaje, DniWolneKatalog dniWolne)
{
    public static readonly Error InnaForma = Error.BusinessRule("ryczalt.rok_bez_ryczaltu", "W tym roku firma nie rozlicza się ryczałtem.");

    public static readonly Error PrzedDzialalnoscia = Error.BusinessRule("ryczalt.przed_dzialalnoscia", "W tym okresie firma jeszcze nie prowadziła działalności albo ewidencji w systemie.");

    public static readonly Error OkresZawieszenia = Error.BusinessRule(
        "ryczalt.okres_zawieszenia", "Działalność była zawieszona przez cały ten okres — ryczałt za ten czas wpłaca się po wznowieniu albo po końcu roku.");

    public static readonly Error BladOkresu = Error.Validation("ryczalt.okres", "Okres w postaci RRRR-MM albo RRRR-Qn, zgodnie z okresem wpłat firmy.");

    public static readonly Error BrakStawkiDomyslnej = Error.BusinessRule(
        "ryczalt.brak_stawki_domyslnej", "Stan początkowy zawiera przychód — ustaw w danych firmy domyślną stawkę ryczałtu, według której ma być opodatkowany.");

    internal sealed record Rozliczenie(
        OkresPodatkowy Okres, KwotyRyczaltu Kwoty, decimal Poprzednie, DateOnly Termin, IReadOnlyList<RyczaltOkresu> Wersje, decimal Zaplacono, IReadOnlyList<string> Ostrzezenia,
        bool Zawieszenie = false)
    {
        public decimal DoZaplaty => Zawieszenie ? 0m : RyczaltOkresu.DoZaplaty(Kwoty, Poprzednie);
    }

    internal sealed record Rok(KwotyRyczaltu Kwoty, decimal Nalezne, decimal Wplacono, DateOnly Termin, IReadOnlyList<string> Ostrzezenia);

    private sealed record Kontekst(RyczaltPit Zasady, TerminyRyczaltu Terminy, DateOnly Pierwszy, StanPoczatkowy? Stan, RodzajOkresu Okresy, decimal? LimitKwartalny);

    /// <summary>Okresy roku od pierwszego miesiąca ewidencji do okresu zawierającego <paramref name="doDnia"/>; każdy zależy od wcześniejszych.</summary>
    internal async Task<Result<IReadOnlyList<Rozliczenie>>> OkresyAsync(int rok, DateOnly doDnia, CancellationToken ct)
    {
        var kontekst = await KontekstAsync(rok, ct).ConfigureAwait(false);
        if (kontekst.IsFailure)
        {
            return kontekst.Error;
        }

        var k = kontekst.Value;
        var firma = await zus.StanAsync(ct).ConfigureAwait(false);
        var ogolne = await OstrzezeniaRokuAsync(k, rok, ct).ConfigureAwait(false);
        var zatwierdzone = await ryczalt.ZatwierdzoneAsync(rok, ct).ConfigureAwait(false);
        var wplaty = await pit.WplatyAsync(ct).ConfigureAwait(false);
        var zamkniete = (await ewidencja.OkresyAsync(rok, ct).ConfigureAwait(false)).Where(o => o.Zamkniety).Select(o => o.Miesiac).ToHashSet();
        var wynik = new List<Rozliczenie>();
        var poprzednie = k.Stan?.Wartosci.ZaliczkiPitZaplacone ?? 0m;
        var start = k.Pierwszy.Year == rok ? k.Pierwszy : new DateOnly(rok, 1, 1);
        for (var okres = OkresPodatkowy.Dla(start, k.Okresy); okres.Rok == rok && okres.Poczatek <= doDnia; okres = okres.Nastepny())
        {
            var kwoty = await KwotyAsync(k, rok, okres.Koniec.Month, roczne: false, ct).ConfigureAwait(false);
            if (kwoty.IsFailure)
            {
                return kwoty.Error;
            }

            var ostrzezenia = new List<string>(ogolne);
            for (var m = okres.Poczatek; m <= okres.Koniec; m = m.AddMonths(1))
            {
                if (m >= k.Pierwszy && !zamkniete.Contains(m.Month))
                {
                    ostrzezenia.Add("ryczalt.ostrzezenie.ewidencja_otwarta");
                    break;
                }
            }

            var kod = okres.ToString();
            var wersje = zatwierdzone.Where(z => z.Okres == kod).ToList();
            var nastepny = okres.Koniec.AddDays(1);

            // Ryczałt za okres zawieszenia wpłaca się w terminie pierwszego okresu po wznowieniu (art. 21 ust. 1d, 1g i 1h), a gdy zawieszenie przechodzi na kolejny rok,
            // do 20 stycznia (ust. 1i–1k) — czyli w terminie ostatniego okresu roku, który dlatego liczy się zwyczajnie.
            var zawieszony = wersje.Count == 0 && okres.Koniec.Month != 12 && ZawieszenieDzialalnosci.CalyOkres(firma.Ulgi, okres.Poczatek, okres.Koniec);
            if (zawieszony)
            {
                ostrzezenia.Add("ryczalt.ostrzezenie.zawieszenie");
            }

            var r = new Rozliczenie(
                okres, kwoty.Value, poprzednie, Przesun(new DateOnly(nastepny.Year, nastepny.Month, k.Terminy.DzienWplaty)), wersje, wplaty.Where(w => w.Okres == kod).Sum(w => w.Kwota),
                ostrzezenia, zawieszony);
            wynik.Add(r);
            poprzednie += wersje.Count > 0 ? wersje[^1].Kwota : r.DoZaplaty;
        }

        return wynik;
    }

    internal async Task<Result<Rozliczenie>> OkresAsync(string? kod, CancellationToken ct)
    {
        if (LiczeniePit.Parsuj(kod) is not { Rodzaj: not RodzajOkresu.Rok } okres)
        {
            return BladOkresu;
        }

        var rok = await OkresyAsync(okres.Rok, okres.Koniec, ct).ConfigureAwait(false);
        return rok.IsFailure ? rok.Error : rok.Value.LastOrDefault(z => z.Okres == okres) is { } z ? z : rok.Value.Any(x => x.Okres.Rodzaj != okres.Rodzaj) ? BladOkresu : PrzedDzialalnoscia;
    }

    internal async Task<Result<Rok>> RokAsync(int rok, DateOnly dzis, CancellationToken ct)
    {
        var kontekst = await KontekstAsync(rok, ct).ConfigureAwait(false);
        if (kontekst.IsFailure)
        {
            return kontekst.Error;
        }

        var k = kontekst.Value;
        var kwoty = await KwotyAsync(k, rok, 12, roczne: true, ct).ConfigureAwait(false);
        if (kwoty.IsFailure)
        {
            return kwoty.Error;
        }

        var okresy = await OkresyAsync(rok, dzis, ct).ConfigureAwait(false);
        if (okresy.IsFailure)
        {
            return okresy.Error;
        }

        var ostrzezenia = await OstrzezeniaRokuAsync(k, rok, ct).ConfigureAwait(false);
        if (dzis <= new DateOnly(rok, 12, 31))
        {
            ostrzezenia.Add("ryczalt.ostrzezenie.rok_w_toku");
        }

        var poczatkowe = k.Stan?.Wartosci.ZaliczkiPitZaplacone ?? 0m;
        return new Rok(
            kwoty.Value,
            poczatkowe + okresy.Value.Sum(o => o.Wersje.Count > 0 ? o.Wersje[^1].Kwota : o.DoZaplaty),
            poczatkowe + (await pit.WplatyAsync(ct).ConfigureAwait(false)).Where(w => w.Rok == rok).Sum(w => w.Kwota),
            TerminZeznania(k, rok), ostrzezenia);
    }

    /// <summary>Termin zeznania PIT-28; <c>null</c>, gdy firma nie rozlicza tego roku ryczałtem.</summary>
    internal async Task<DateOnly?> TerminZeznaniaAsync(int rok, CancellationToken ct)
    {
        var k = await KontekstAsync(rok, ct).ConfigureAwait(false);
        return k.IsFailure ? null : TerminZeznania(k.Value, rok);
    }

    private DateOnly TerminZeznania(Kontekst k, int rok) => Przesun(new DateOnly(rok + 1, k.Terminy.MiesiacZeznania, k.Terminy.DzienZeznania));

    private DateOnly Przesun(DateOnly dzien) => DzienRoboczy.Przesun(dzien, PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny);

    private async Task<Result<Kontekst>> KontekstAsync(int rok, CancellationToken ct)
    {
        var stan = await zus.StanAsync(ct).ConfigureAwait(false);
        if (LiczenieZus.PierwszyMiesiac(stan) is not { } pierwszy || pierwszy.Year > rok)
        {
            return PrzedDzialalnoscia;
        }

        var koniec = new DateOnly(rok, 12, 31);
        if (stan.Firma!.NaDzien(RodzajUstawienia.FormaOpodatkowania, koniec)?.Wartosc != StawkiRyczaltu.Forma)
        {
            return InnaForma;
        }

        var zestaw = await reguly.ForAsync(koniec, ct).ConfigureAwait(false);
        var zasady = zestaw.Ryczalt();
        var terminy = zestaw.Get(RyczaltRuleKeys.Terminy);
        if (zasady.IsFailure || terminy.IsFailure)
        {
            return zasady.IsFailure ? zasady.Error : terminy.Error;
        }

        // Sposób wpłacania dotyczy całego roku; wybór zgłasza się w zeznaniu za ten rok (art. 21 ust. 1c).
        var poczatekRoku = pierwszy.Year == rok ? pierwszy.AddMonths(1).AddDays(-1) : new DateOnly(rok, 1, 1);
        var kwartalne = stan.Firma.NaDzien(RodzajUstawienia.OkresZaliczekPit, poczatekRoku)?.Wartosc == "Kwartalny";
        var limit = zestaw.Get(RyczaltRuleKeys.Kwartalnie);
        return new Kontekst(
            zasady.Value, terminy.Value, pierwszy, stan.StanyPoczatkowe.FirstOrDefault(s => s.Rok == rok), kwartalne ? RodzajOkresu.Kwartal : RodzajOkresu.Miesiac,
            kwartalne && limit.IsSuccess ? limit.Value.LimitPrzychodu : null);
    }

    /// <summary>Przychód roku z księgi i ewidencji do miesiąca włącznie. Stan początkowy jest w obu kolumnach wyniku, więc raz go odejmujemy.</summary>
    internal async Task<decimal> PrzychodRokuAsync(int rok, int doMiesiaca, CancellationToken ct)
    {
        var stan = await zus.StanAsync(ct).ConfigureAwait(false);
        return (await zus.WynikRokuAsync(rok, ct).ConfigureAwait(false)).Miesiace.Take(doMiesiaca).Sum(m => m.Przychod + m.PrzychodRyczaltu)
            - (stan.StanyPoczatkowe.FirstOrDefault(s => s.Rok == rok)?.Wartosci.PrzychodNarastajaco ?? 0m);
    }

    /// <summary>Limity przychodu z poprzedniego roku (art. 6 ust. 4 i art. 21 ust. 1b). Niepełny rok w systemie może limitu nie wykazać.</summary>
    private async Task<List<string>> OstrzezeniaRokuAsync(Kontekst k, int rok, CancellationToken ct)
    {
        var wynik = new List<string>();
        var poprzedni = await PrzychodRokuAsync(rok - 1, 12, ct).ConfigureAwait(false);
        if (poprzedni > k.Zasady.LimitPrzychodu)
        {
            wynik.Add("ryczalt.ostrzezenie.limit");
        }

        if (poprzedni > k.LimitKwartalny)
        {
            wynik.Add("ryczalt.ostrzezenie.limit_kwartalny");
        }

        if (k.Stan?.Wartosci.PrzychodNarastajaco is not (null or 0m))
        {
            wynik.Add("ryczalt.ostrzezenie.stan_poczatkowy");
        }

        return wynik;
    }

    private async Task<Result<KwotyRyczaltu>> KwotyAsync(Kontekst k, int rok, int doMiesiaca, bool roczne, CancellationToken ct)
    {
        var przychody = KsiegowanieEwidencji.Sumy((await ewidencja.ZaksiegowaneAsync(rok, ct).ConfigureAwait(false)).Where(w => w.Miesiac <= doMiesiaca));
        var poczatkowe = await ksiegowanie.PoczatkoweAsync(rok, ct).ConfigureAwait(false);
        if (poczatkowe.Kwota != 0m)
        {
            if (poczatkowe.Stawka is null)
            {
                return BrakStawkiDomyslnej;
            }

            przychody[poczatkowe.Stawka] = przychody.GetValueOrDefault(poczatkowe.Stawka) + poczatkowe.Kwota;
        }

        var stan = await zus.StanAsync(ct).ConfigureAwait(false);
        var spoleczne = (await zus.WynikRokuAsync(rok, ct).ConfigureAwait(false)).Miesiace.Take(doMiesiaca).Sum(m => m.SkladkiSpoleczne);
        var zdrowotna = (k.Stan?.Wartosci.SkladkiZdrowotneZaplacone ?? 0m) + stan.Platnosci.Where(p => p.Data.Year == rok && p.Data.Month <= doMiesiaca).Sum(p => p.Zdrowotna);
        decimal straty = 0m, inne = 0m;
        foreach (var o in (await pit.OdliczeniaAsync(ct).ConfigureAwait(false)).Where(o => o.Rok == rok))
        {
            // Odliczenie od podatku nie dotyczy ryczałtu, więc każde dozwolone zmniejsza przychód.
            if (rodzaje.FirstOrDefault(r => r.Kod == o.Rodzaj) is not { OdPodatku: false } rodzaj || !rodzaj.Dozwolone(StawkiRyczaltu.Forma)
                || (!roczne && (rodzaj.TylkoRoczne(StawkiRyczaltu.Forma) || o.OdMiesiaca is null || o.OdMiesiaca > doMiesiaca)))
            {
                continue;
            }

            if (rodzaj.DotyczyStraty)
            {
                straty += o.Kwota;
            }
            else
            {
                inne += o.Kwota;
            }
        }

        return KwotyRyczaltu.Oblicz(new DaneRyczaltu(przychody, straty, spoleczne, zdrowotna, inne), k.Zasady);
    }
}
