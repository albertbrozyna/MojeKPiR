using System.Globalization;
using System.Text;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi.Parsing;

/// <summary>
/// Konfigurowalny parser CSV: separator, kodowanie, format daty/kwoty i kolumny pochodzą z profilu (dane per firma). Komórki są traktowane wyłącznie
/// jako tekst — nic nie jest wykonywane ani interpretowane jako formuła; limity liczby wierszy i długości komórki chronią przed nadużyciem.
/// </summary>
public sealed class CsvStatementParser : IStatementParser
{
    private const int MaksDlugoscKomorki = 4000;

    public string Kod => "csv";

    public string Nazwa => "CSV z profilem mapowania kolumn";

    public bool WymagaProfilu => true;

    public bool CzyObsluguje(ReadOnlySpan<byte> poczatek) => false;

    public Result<ParsedStatement> Parsuj(ReadOnlyMemory<byte> tresc, ParserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Profil is not { } profil)
        {
            return ParserSupport.Blad("Format CSV wymaga profilu mapowania kolumn.");
        }

        var poprawny = profil.Waliduj();
        if (poprawny.IsFailure)
        {
            return poprawny.Error;
        }

        string tekst;
        try
        {
            tekst = ParserSupport.UsunBom(Dekoduj(tresc.Span, profil.Kodowanie));
        }
        catch (Exception ex) when (ex is ArgumentException or DecoderFallbackException)
        {
            return ParserSupport.Blad("Plik nie jest poprawnym tekstem w zadeklarowanym kodowaniu.");
        }

        var wiersze = Czytaj(tekst, profil.Separator, out var przekroczono);
        if (przekroczono)
        {
            return ParserSupport.Blad($"Plik ma za dużo wierszy (limit {ParserSupport.MaksLinii}) albo zbyt długą komórkę.");
        }

        var dane = wiersze.Skip(profil.PominWierszy).ToList();
        var indeksy = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (profil.MaNaglowek)
        {
            if (dane.Count == 0)
            {
                return ParserSupport.Blad("Brak wiersza nagłówka.");
            }

            for (var i = 0; i < dane[0].Length; i++)
            {
                indeksy.TryAdd(dane[0][i].Trim(), i);
            }

            dane = dane.Skip(1).ToList();
        }

        var kolumna = (string? nazwa) => Rozwiaz(nazwa, indeksy);
        var cData = kolumna(profil.KolumnaDataKsiegowania);
        var cDataOp = kolumna(profil.KolumnaDataOperacji);
        var cKwota = kolumna(profil.KolumnaKwota);
        var cObc = kolumna(profil.KolumnaObciazenia);
        var cUzn = kolumna(profil.KolumnaUznania);
        var cWaluta = kolumna(profil.KolumnaWaluta);
        var cKontr = kolumna(profil.KolumnaKontrahent);
        var cIban = kolumna(profil.KolumnaIban);
        var cRef = kolumna(profil.KolumnaReferencja);
        var cSaldo = kolumna(profil.KolumnaSaldo);
        var cTytul = profil.KolumnyTytulu.Select(k => kolumna(k)).ToList();

        var brakujace = profil.Kolumny().Where(k => Rozwiaz(k, indeksy) < 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (brakujace.Count > 0)
        {
            return ParserSupport.Blad($"W pliku nie znaleziono kolumn z profilu: {string.Join(", ", brakujace.Take(5))}.");
        }

        var transakcje = new List<ParsedTransaction>();
        var bledy = new List<string>();
        for (var i = 0; i < dane.Count; i++)
        {
            var w = dane[i];
            if (w.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var numer = profil.PominWierszy + (profil.MaNaglowek ? 1 : 0) + i + 1;
            if (!TryData(Komorka(w, cData), profil.FormatDaty, out var data))
            {
                bledy.Add($"wiersz {numer}: niepoprawna data księgowania");
                continue;
            }

            DateOnly? dataOp = null;
            if (cDataOp >= 0 && !string.IsNullOrWhiteSpace(Komorka(w, cDataOp)))
            {
                if (!TryData(Komorka(w, cDataOp), profil.FormatDaty, out var d))
                {
                    bledy.Add($"wiersz {numer}: niepoprawna data operacji");
                    continue;
                }

                dataOp = d;
            }

            if (!TryKwotaWiersza(w, profil, cKwota, cObc, cUzn, out var kwota))
            {
                bledy.Add($"wiersz {numer}: niepoprawna kwota");
                continue;
            }

            decimal? saldo = null;
            if (cSaldo >= 0 && !string.IsNullOrWhiteSpace(Komorka(w, cSaldo)))
            {
                if (!ParserSupport.TryKwota(Komorka(w, cSaldo), profil.SeparatorDziesietny, out var s))
                {
                    bledy.Add($"wiersz {numer}: niepoprawne saldo");
                    continue;
                }

                saldo = s;
            }

            var tytul = string.Join(' ', cTytul.Select(c => Komorka(w, c).Trim()).Where(t => t.Length > 0));
            var waluta = cWaluta >= 0 ? Komorka(w, cWaluta).Trim().ToUpperInvariant() : string.Empty;
            transakcje.Add(new ParsedTransaction(
                data, dataOp, kwota, waluta.Length == 0 ? null : waluta, Nul(Komorka(w, cKontr)), NormalizujIban(Nul(Komorka(w, cIban))), Nul(tytul), Nul(Komorka(w, cRef)), saldo));
        }

        if (bledy.Count > 0)
        {
            return ParserSupport.Blad($"Błędy w pliku ({bledy.Count}): {string.Join("; ", bledy.Take(5))}.");
        }

        var ostrz = new List<string>();
        return new ParsedStatement(
            null, null, transakcje.Count == 0 ? null : transakcje.Min(t => t.DataKsiegowania), transakcje.Count == 0 ? null : transakcje.Max(t => t.DataKsiegowania),
            null, null, transakcje, ostrz);
    }

    private static bool TryKwotaWiersza(string[] w, MapowanieCsv profil, int cKwota, int cObc, int cUzn, out decimal kwota)
    {
        kwota = 0m;
        if (cKwota >= 0)
        {
            return ParserSupport.TryKwota(Komorka(w, cKwota), profil.SeparatorDziesietny, out kwota);
        }

        var obc = Komorka(w, cObc);
        var uzn = Komorka(w, cUzn);
        var maObc = !string.IsNullOrWhiteSpace(obc);
        var maUzn = !string.IsNullOrWhiteSpace(uzn);
        if (maObc == maUzn)
        {
            return false;
        }

        if (!ParserSupport.TryKwota(maObc ? obc : uzn, profil.SeparatorDziesietny, out var wartosc))
        {
            return false;
        }

        kwota = maObc ? -Math.Abs(wartosc) : Math.Abs(wartosc);
        return true;
    }

    private static string? NormalizujIban(string? s) => s is null ? null : ParserSupport.NormalizujRachunek(s) ?? s;

    private static string? Nul(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string Komorka(string[] w, int i) => i >= 0 && i < w.Length ? w[i] : string.Empty;

    private static int Rozwiaz(string? nazwa, Dictionary<string, int> indeksy)
    {
        if (string.IsNullOrWhiteSpace(nazwa))
        {
            return -1;
        }

        var n = nazwa.Trim();
        if (MapowanieCsv.PoprawnyNumerKolumny(n))
        {
            return int.Parse(n.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture) - 1;
        }

        return indeksy.TryGetValue(n, out var i) ? i : -1;
    }

    private static bool TryData(string text, string format, out DateOnly data)
    {
        var t = text.Trim();
        if (!format.Contains(' ', StringComparison.Ordinal))
        {
            var cut = t.IndexOfAny([' ', 'T']);
            if (cut > 0)
            {
                t = t[..cut];
            }
        }

        return DateOnly.TryParseExact(t, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out data);
    }

    private static string Dekoduj(ReadOnlySpan<byte> bytes, string kodowanie)
    {
        if (kodowanie.Equals("windows-1250", StringComparison.OrdinalIgnoreCase) || kodowanie.Equals("iso-8859-2", StringComparison.OrdinalIgnoreCase))
        {
            // Strony kodowe są w pakiecie platformy (bez dodatkowych zależności); dekoder zastępuje błędne bajty znakiem zastępczym, nie rzuca wyjątku.
            var enc = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(kodowanie)
                ?? throw new ArgumentException("Nieobsługiwane kodowanie.", nameof(kodowanie));
            return enc.GetString(bytes);
        }

        return new UTF8Encoding(false, true).GetString(bytes);
    }

    /// <summary>Czytnik CSV (RFC 4180): cudzysłowy, podwojone cudzysłowy, nowe linie w komórkach. Przekroczenie limitów przerywa odczyt.</summary>
    internal static List<string[]> Czytaj(string tekst, char separator, out bool przekroczono)
    {
        var wiersze = new List<string[]>();
        var pola = new List<string>();
        var biezace = new StringBuilder();
        var wCudzyslowie = false;
        przekroczono = false;
        for (var i = 0; i < tekst.Length; i++)
        {
            var c = tekst[i];
            if (wCudzyslowie)
            {
                if (c == '"')
                {
                    if (i + 1 < tekst.Length && tekst[i + 1] == '"')
                    {
                        biezace.Append('"');
                        i++;
                    }
                    else
                    {
                        wCudzyslowie = false;
                    }
                }
                else
                {
                    biezace.Append(c);
                }
            }
            else if (c == '"' && biezace.Length == 0)
            {
                wCudzyslowie = true;
            }
            else if (c == separator)
            {
                pola.Add(biezace.ToString());
                biezace.Clear();
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < tekst.Length && tekst[i + 1] == '\n')
                {
                    i++;
                }

                pola.Add(biezace.ToString());
                biezace.Clear();
                wiersze.Add([.. pola]);
                pola.Clear();
                if (wiersze.Count > ParserSupport.MaksLinii)
                {
                    przekroczono = true;
                    return wiersze;
                }
            }
            else
            {
                biezace.Append(c);
            }

            if (biezace.Length > MaksDlugoscKomorki)
            {
                przekroczono = true;
                return wiersze;
            }
        }

        if (biezace.Length > 0 || pola.Count > 0)
        {
            pola.Add(biezace.ToString());
            wiersze.Add([.. pola]);
        }

        return wiersze;
    }
}
