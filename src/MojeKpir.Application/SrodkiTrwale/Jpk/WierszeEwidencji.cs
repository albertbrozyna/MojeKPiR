using MojeKpir.Application.Jpk;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.SrodkiTrwale.Jpk;

/// <summary>Wykreślenie z ewidencji (pola G_18–G_21).</summary>
public sealed record WykreslenieSt(DateOnly Data, string Przyczyna, string Dokument, string? NumerKsef);

/// <summary>Wiersz ewidencji środków trwałych wg stanu na koniec okresu; kody już w postaci ze schematu.</summary>
public sealed record WierszSt(
    bool Wnip, DateOnly DataNabycia, DateOnly DataPrzyjecia, string? Dokument, string SposobNabycia, string Nazwa, string? SymbolKst, string Metoda, decimal StawkaPodstawowa,
    decimal? StawkaPoKorekcie, decimal WartoscPoczatkowa, decimal? WartoscZaktualizowana, decimal OdpisyRoku, decimal OdpisyNarastajaco, decimal? ZmianaWartosci, WykreslenieSt? Wykreslenie);

/// <summary>Wybór środków i wyliczenie wierszy JPK_ST z kart ewidencji (ADR-096) — bez dostępu do bazy.</summary>
public static class WierszeEwidencji
{
    private const int NajwyzejNumerow = 20;

    /// <summary>
    /// Środki wprowadzone do końca okresu i niewykreślone przed jego początkiem. Kwoty, zwiększenia i wykreślenie — tylko z dat do końca okresu,
    /// więc plik za zamknięty rok nie zmienia się po późniejszych operacjach. <paramref name="wykaz"/> (ryczałt) nie zawiera metody ani odpisów, więc o nich nie ostrzega.
    /// </summary>
    public static (IReadOnlyList<WierszSt> Wiersze, IReadOnlyList<OstrzezenieJpk> Ostrzezenia) Zbuduj(
        IEnumerable<SrodekTrwaly> srodki, RegulaJpkSt regula, DateOnly od, DateOnly @do, bool wykaz = false)
    {
        ArgumentNullException.ThrowIfNull(srodki);
        ArgumentNullException.ThrowIfNull(regula);
        var koniec = MiesiacAmortyzacji.Z(@do);
        var (wiersze, bezSposobu, bezPrzyczyny, bezMetody, zalegle) = (new List<WierszSt>(), new List<string>(), new List<string>(), new List<string>(), new List<string>());
        foreach (var s in srodki.Where(s => s.DataWprowadzenia <= @do && (s.DataZbycia is not { } z || z >= od)).OrderBy(s => s.DataWprowadzenia).ThenBy(s => s.NumerInwentarzowy, StringComparer.Ordinal))
        {
            var zmiany = s.Zmiany.Where(z => z.Data <= @do).ToList();
            var odpisy = s.Odpisy.Where(o => o.Okres <= koniec).ToList();
            var podstawowa = s.StawkaWykazuProc > 0m ? s.StawkaWykazuProc : s.StawkaProc;
            if (s.SposobNabycia is null)
            {
                bezSposobu.Add(s.NumerInwentarzowy);
            }

            if (!regula.Metody.TryGetValue(s.Metoda, out var metoda))
            {
                bezMetody.Add(s.NumerInwentarzowy);
            }

            if (s.Plan().Select(p => s.Ksiegowanie(new MiesiacAmortyzacji(p.Rok, p.Miesiac))).Any(k => k <= koniec && s.Odpisy.All(o => o.Okres != k)))
            {
                zalegle.Add(s.NumerInwentarzowy);
            }

            WykreslenieSt? wykreslenie = null;
            if (s.DataZbycia is { } data && data <= @do)
            {
                // Karty sprzedane przed etapem 10c nie mają zapisanej przyczyny, ale wynika ona ze stanu.
                var przyczyna = s.PrzyczynaWykreslenia ?? (s.Status == StatusSrodkaTrwalego.Sprzedany ? PrzyczynaWykresleniaSrodka.Sprzedaz : null);
                if (przyczyna is null)
                {
                    bezPrzyczyny.Add(s.NumerInwentarzowy);
                }

                wykreslenie = new WykreslenieSt(data, Kod(regula.PrzyczynyWykreslenia, przyczyna, regula.InnaPrzyczyna), s.OpisZbycia ?? s.NumerInwentarzowy, s.NumerKsefZbycia);
            }

            var zmianaOkresu = zmiany.Where(z => z.Data >= od).Sum(z => z.Kwota);
            wiersze.Add(new WierszSt(
                s.Rodzaj == RodzajSrodkaTrwalego.Wnip, s.DataNabycia, s.DataPrzyjecia, s.DowodNabycia, Kod(regula.SposobyNabycia, s.SposobNabycia, regula.InnySposobNabycia), s.Nazwa, s.SymbolKst,
                metoda ?? regula.InnaMetoda, podstawowa, s.StawkaProc == podstawowa ? null : s.StawkaProc, s.WartoscPoczatkowa,
                zmiany.Count > 0 ? s.WartoscPoczatkowa + zmiany.Sum(z => z.Kwota) : null, odpisy.Where(o => o.Rok == @do.Year).Sum(o => o.Kwota), odpisy.Sum(o => o.Kwota),
                zmianaOkresu == 0m ? null : zmianaOkresu, wykreslenie));
        }

        var ostrzezenia = new List<OstrzezenieJpk>();
        void Ostrzez(string kod, List<string> numery)
        {
            if (numery.Count > 0)
            {
                var lista = string.Join(", ", numery.Take(NajwyzejNumerow)) + (numery.Count > NajwyzejNumerow ? " …" : string.Empty);
                ostrzezenia.Add(new OstrzezenieJpk(kod, new Dictionary<string, object?> { ["numery"] = lista }));
            }
        }

        if (!wykaz)
        {
            Ostrzez("jpk.ostrzezenie.st_zalegle_odpisy", zalegle);
        }

        Ostrzez("jpk.ostrzezenie.st_sposob_nabycia", bezSposobu);
        Ostrzez("jpk.ostrzezenie.st_przyczyna", bezPrzyczyny);
        if (!wykaz)
        {
            Ostrzez("jpk.ostrzezenie.st_metoda", bezMetody);
        }

        return (wiersze, ostrzezenia);
    }

    private static string Kod<T>(IReadOnlyDictionary<T, string> kody, T? wartosc, string inne)
        where T : struct => wartosc is { } w && kody.TryGetValue(w, out var kod) ? kod : inne;
}
