using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Ocr;

namespace MojeKpir.Infrastructure.Ocr;

/// <summary>
/// Adapter OCR przez zewnętrzne narzędzie <c>tesseract</c> (Apache-2.0; opcjonalne — włączane ścieżką <c>Ocr:Tesseract:Path</c>). Wywołanie bez powłoki
/// (<c>ArgumentList</c>), stałe nazwy plików w prywatnym katalogu tymczasowym (0700, usuwanym po użyciu), kod języka walidowany whitelistą, wyczyszczone środowisko
/// procesu, limit czasu i rozmiaru wyjścia, zabicie drzewa procesów po przekroczeniu czasu, limit wymiarów obrazu (ochrona przed bombą dekompresji).
/// Treść wejściowa zawsze pochodzi z walidowanego (sygnatura) załącznika. Proces nie potrzebuje sieci — zalecany zakaz ruchu wychodzącego (docs/OCR.md).
/// </summary>
public sealed partial class TesseractCliOcrEngine(IOptions<OcrOptions> options) : IOcrEngine
{
    public const string KodSilnika = "tesseract";
    private const int MaksWyjscie = 20 * 1024 * 1024;
    private const long MaksPikseli = 50_000_000;

    public string Kod => KodSilnika;

    public int Priorytet => 50;

    public bool Dostepny => !string.IsNullOrWhiteSpace(options.Value.Tesseract.Path) && File.Exists(options.Value.Tesseract.Path);

    public bool Obsluguje(string typTresci) => typTresci is "image/png" or "image/jpeg";

    [GeneratedRegex(@"^[a-z]{3}(?:_[a-z]{1,10})?(?:\+[a-z]{3}(?:_[a-z]{1,10})?){0,3}$", RegexOptions.CultureInvariant, 250)]
    public static partial Regex JezykRegex();

    public async Task<TekstDokumentu> RozpoznajAsync(WejscieOcr wejscie, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wejscie);
        var o = options.Value;
        if (!Dostepny)
        {
            throw new OcrException("ocr.brak_silnika");
        }

        if (!JezykRegex().IsMatch(wejscie.Jezyk))
        {
            throw new OcrException("ocr.konfiguracja_jezyka");
        }

        var rozszerzenie = wejscie.TypTresci == "image/png" ? ".png" : ".jpg";
        var wymiary = WymiaryObrazu.Odczytaj(wejscie.Tresc.Span, wejscie.TypTresci);
        if (wymiary is null || wymiary.Value.Szer < 1 || wymiary.Value.Wys < 1 || (long)wymiary.Value.Szer * wymiary.Value.Wys > MaksPikseli)
        {
            throw new OcrException("ocr.obraz_nieprawidlowy");
        }

        var katalog = UtworzKatalogRoboczy(o.Tesseract.KatalogTymczasowy);
        try
        {
            var plik = "wejscie" + rozszerzenie;
            await File.WriteAllBytesAsync(Path.Combine(katalog, plik), wejscie.Tresc.ToArray(), cancellationToken).ConfigureAwait(false);
            var tsv = await UruchomAsync(o.Tesseract, katalog, plik, wejscie.Jezyk, cancellationToken).ConfigureAwait(false);
            var linie = ParsujTsv(tsv);
            return linie.Count == 0 ? throw new OcrException("ocr.pusty_tekst") : new TekstDokumentu(linie, KodSilnika, 1);
        }
        finally
        {
            try
            {
                Directory.Delete(katalog, recursive: true);
            }
            catch (IOException)
            {
                // sprzątanie best-effort; katalog ma losową nazwę i prawa 0700
            }
        }
    }

    private static string UtworzKatalogRoboczy(string baza)
    {
        var korzen = string.IsNullOrWhiteSpace(baza) ? Path.GetTempPath() : baza;
        Directory.CreateDirectory(korzen);
        var nazwa = "mkpir-ocr-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
        var sciezka = Path.Combine(korzen, nazwa);
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(sciezka);
        }
        else
        {
            Directory.CreateDirectory(sciezka, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return sciezka;
    }

    private static async Task<string> UruchomAsync(TesseractOptions o, string katalog, string plik, string jezyk, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(o.Path)
        {
            WorkingDirectory = katalog,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { plik, "stdout", "-l", jezyk, "--psm", "6", "tsv" })
        {
            start.ArgumentList.Add(a);
        }

        // Czyste środowisko: bez odziedziczonych zmiennych (proxy, sekrety); tylko to, czego potrzebuje tesseract.
        start.Environment.Clear();
        start.Environment["OMP_THREAD_LIMIT"] = "1";
        start.Environment["LC_ALL"] = "C";
        start.Environment["HOME"] = katalog;
        if (Environment.GetEnvironmentVariable("TESSDATA_PREFIX") is { Length: > 0 } tessdata && Directory.Exists(tessdata))
        {
            start.Environment["TESSDATA_PREFIX"] = tessdata;
        }

        using var proces = new Process { StartInfo = start };
        if (!proces.Start())
        {
            throw new OcrException("ocr.tesseract_blad");
        }

        proces.StandardInput.Close();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(o.TimeoutSekundy, 1, 600)));
        try
        {
            var wyjscie = CzytajOgraniczonoAsync(proces.StandardOutput, limit.Token);
            var bledy = CzytajOgraniczonoAsync(proces.StandardError, limit.Token);
            await proces.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            var tekst = await wyjscie.ConfigureAwait(false);
            _ = await bledy.ConfigureAwait(false);
            return proces.ExitCode == 0 ? tekst : throw new OcrException("ocr.tesseract_blad");
        }
        catch (OperationCanceledException)
        {
            Zabij(proces);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new OcrException("ocr.timeout");
        }
        catch (OcrException)
        {
            Zabij(proces);
            throw;
        }
    }

    private static void Zabij(Process proces)
    {
        try
        {
            if (!proces.HasExited)
            {
                proces.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // proces już zakończony
        }
    }

    private static async Task<string> CzytajOgraniczonoAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder();
        var bufor = new char[8192];
        int n;
        while ((n = await reader.ReadAsync(bufor.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (sb.Length + n > MaksWyjscie)
            {
                throw new OcrException("ocr.za_duzo_tekstu");
            }

            sb.Append(bufor, 0, n);
        }

        return sb.ToString();
    }

    /// <summary>TSV Tesseract: poziom 1 = strona (rozmiar w px), poziom 5 = słowo. Słowa grupowane w linie (blok/akapit/linia); region normalizowany do 0..1.</summary>
    public static List<LiniaOcr> ParsujTsv(string tsv)
    {
        var wynik = new List<LiniaOcr>();
        int szer = 0, wys = 0;
        var biezacy = new List<(int L, int T, int W, int H, decimal Conf, string Text)>();
        string? klucz = null;

        void Zamknij()
        {
            if (biezacy.Count > 0 && szer > 0 && wys > 0)
            {
                var lewo = biezacy.Min(s => s.L);
                var gora = biezacy.Min(s => s.T);
                var prawo = biezacy.Max(s => s.L + s.W);
                var dol = biezacy.Max(s => s.T + s.H);
                var region = new RegionOcr(
                    1, Math.Round((decimal)lewo / szer, 4), Math.Round((decimal)gora / wys, 4), Math.Round((decimal)(prawo - lewo) / szer, 4), Math.Round((decimal)(dol - gora) / wys, 4));
                wynik.Add(new LiniaOcr(string.Join(' ', biezacy.Select(s => s.Text)), region, Math.Round(biezacy.Average(s => s.Conf) / 100m, 3)));
            }

            biezacy = [];
        }

        foreach (var linia in tsv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            var k = linia.TrimEnd('\r').Split('\t');
            if (k.Length < 12 || !int.TryParse(k[0], NumberStyles.None, CultureInfo.InvariantCulture, out var poziom))
            {
                continue;
            }

            if (poziom == 1)
            {
                _ = int.TryParse(k[8], NumberStyles.None, CultureInfo.InvariantCulture, out szer);
                _ = int.TryParse(k[9], NumberStyles.None, CultureInfo.InvariantCulture, out wys);
                continue;
            }

            if (poziom != 5 || string.IsNullOrWhiteSpace(k[11]))
            {
                continue;
            }

            var nowyKlucz = string.Join('.', k[2], k[3], k[4]);
            if (nowyKlucz != klucz)
            {
                Zamknij();
                klucz = nowyKlucz;
            }

            if (int.TryParse(k[6], NumberStyles.None, CultureInfo.InvariantCulture, out var l) && int.TryParse(k[7], NumberStyles.None, CultureInfo.InvariantCulture, out var t)
                && int.TryParse(k[8], NumberStyles.None, CultureInfo.InvariantCulture, out var w) && int.TryParse(k[9], NumberStyles.None, CultureInfo.InvariantCulture, out var h)
                && decimal.TryParse(k[10], NumberStyles.Float, CultureInfo.InvariantCulture, out var conf))
            {
                biezacy.Add((l, t, w, h, Math.Clamp(conf, 0m, 100m), k[11].Trim()));
            }
        }

        Zamknij();
        return wynik;
    }
}

/// <summary>Wymiary obrazu z nagłówka (PNG IHDR, JPEG SOFn) bez dekodowania pikseli.</summary>
internal static class WymiaryObrazu
{
    public static (int Szer, int Wys)? Odczytaj(ReadOnlySpan<byte> b, string typ)
    {
        if (typ == "image/png")
        {
            return b.Length >= 24 && b[12] == (byte)'I' && b[13] == (byte)'H' && b[14] == (byte)'D' && b[15] == (byte)'R'
                ? (Int(b, 16), Int(b, 20))
                : null;
        }

        var i = 2;
        while (i + 9 < b.Length)
        {
            if (b[i] != 0xFF)
            {
                i++;
                continue;
            }

            var marker = b[i + 1];
            if (marker is 0xD8 or 0x01 || marker is >= 0xD0 and <= 0xD7 || marker == 0xFF)
            {
                i += marker == 0xFF ? 1 : 2;
                continue;
            }

            var dlugosc = (b[i + 2] << 8) | b[i + 3];
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                return ((b[i + 7] << 8) | b[i + 8], (b[i + 5] << 8) | b[i + 6]);
            }

            i += 2 + Math.Max(dlugosc, 2);
        }

        return null;
    }

    private static int Int(ReadOnlySpan<byte> b, int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
}
