using System.Globalization;
using System.Text.RegularExpressions;
using MojeKpir.Application.Jpk;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ryczalt.Jpk;

/// <summary>Wiersz JPK_EWP (pola K_1–K_10) w postaci ze schematu: jedna kwota i jedna stawka.</summary>
public sealed record WierszEwp(
    int Lp, DateOnly DataWpisu, DateOnly DataPrzychodu, string NumerDowodu, string? NumerKsef, string? KodKraju, string? Identyfikator, decimal Kwota, string Stawka, string? Uwagi);

/// <summary>Wiersze JPK_EWP z zaksięgowanych zapisów ewidencji (ADR-105) — bez dostępu do bazy.</summary>
public static partial class WierszeEwp
{
    public const int MaksymalnaDlugoscUwag = 256;
    private const int NajwyzejPozycji = 20;

    /// <summary>
    /// Zapis z kilkoma stawkami daje tyle wierszy, ile ma stawek, z tą samą liczbą porządkową. <paramref name="numeryKsef"/> — numery nadane po zaksięgowaniu,
    /// wg identyfikatora zapisu.
    /// </summary>
    public static Result<(IReadOnlyList<WierszEwp> Wiersze, IReadOnlyList<OstrzezenieJpk> Ostrzezenia)> Zbuduj(
        IEnumerable<WpisEwidencji> wpisy, RegulaJpkEwp regula, IReadOnlyDictionary<Guid, string> numeryKsef)
    {
        ArgumentNullException.ThrowIfNull(wpisy);
        ArgumentNullException.ThrowIfNull(regula);
        ArgumentNullException.ThrowIfNull(numeryKsef);
        var (wiersze, zlyKsef, obcieteUwagi) = (new List<WierszEwp>(), new List<string>(), new List<string>());
        foreach (var w in wpisy.Where(w => w.Status == StatusWpisuEwidencji.Zaksiegowany).OrderBy(w => w.Lp))
        {
            var lp = w.Lp!.Value;
            var pozycja = lp.ToString(CultureInfo.InvariantCulture);
            var ksef = w.NumerKsef ?? numeryKsef.GetValueOrDefault(w.Id.Value);
            if (ksef is not null && !WzorNumeruKsef().IsMatch(ksef))
            {
                zlyKsef.Add(pozycja);
                ksef = null;
            }

            var uwagi = w.Uwagi;
            if (uwagi?.Length > MaksymalnaDlugoscUwag)
            {
                obcieteUwagi.Add(pozycja);
                // Obcięcie w środku pary zastępczej dałoby niepoprawny XML.
                uwagi = uwagi[..(char.IsHighSurrogate(uwagi[MaksymalnaDlugoscUwag - 1]) ? MaksymalnaDlugoscUwag - 1 : MaksymalnaDlugoscUwag)];
            }

            var kraj = w.KodKraju is { } k ? regula.KrajeIdentyfikatora.GetValueOrDefault(k, k) : null;
            foreach (var (kolumna, kwota) in w.Kolumny.OrderByDescending(p => decimal.Parse(p.Key.Replace('_', '.'), CultureInfo.InvariantCulture)))
            {
                if (!regula.Stawki.TryGetValue(kolumna, out var stawka))
                {
                    return Error.BusinessRule("ryczalt.jpk_stawka", $"Stawka {kolumna.Replace('_', ',')}% z poz. {lp} nie ma odpowiednika w schemacie JPK_EWP.")
                        .WithArgs(("stawka", kolumna.Replace('_', ',')), ("lp", lp));
                }

                wiersze.Add(new WierszEwp(lp, w.DataWpisu!.Value, w.DataPrzychodu, w.NumerDowodu, ksef, kraj, w.IdentyfikatorKontrahenta, kwota, stawka, uwagi));
            }
        }

        var ostrzezenia = new List<OstrzezenieJpk>();
        void Ostrzez(string kod, List<string> pozycje)
        {
            if (pozycje.Count > 0)
            {
                var lista = string.Join(", ", pozycje.Take(NajwyzejPozycji)) + (pozycje.Count > NajwyzejPozycji ? " …" : string.Empty);
                ostrzezenia.Add(new OstrzezenieJpk(kod, new Dictionary<string, object?> { ["pozycje"] = lista }));
            }
        }

        Ostrzez("jpk.ostrzezenie.ewp_numer_ksef", zlyKsef);
        Ostrzez("jpk.ostrzezenie.ewp_uwagi", obcieteUwagi);
        return (wiersze, ostrzezenia);
    }

    /// <summary>Wzorzec typu TNumerKSeF ze schematu JPK_EWP (4).</summary>
    [GeneratedRegex(
        @"^([1-9](([0-9][1-9])|([1-9][0-9]))[0-9]{7}|M[0-9]{9}|[A-Z]{3}[0-9]{7})-(20[2-9][0-9]|2[1-9][0-9]{2}|[3-9][0-9]{3})(0[1-9]|1[0-2])(0[1-9]|[1-2][0-9]|3[0-1])-([0-9A-F]{6})-?([0-9A-F]{6})-([0-9A-F]{2})\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex WzorNumeruKsef();
}
