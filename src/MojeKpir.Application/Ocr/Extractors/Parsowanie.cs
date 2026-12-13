using System.Globalization;
using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Identyfikatory;

namespace MojeKpir.Application.Ocr.Extractors;

/// <summary>Normalizacja i walidacja wartości pól szkicu (kwoty jako tekst dziesiętny, bez liczb zmiennoprzecinkowych). Czyste funkcje, bez I/O.</summary>
public static partial class Parsowanie
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>Kwota z dwoma miejscami po przecinku/kropce, ew. z separatorami tysięcy (spacja, spacja niełamliwa, kropka): „1 234,56”, „1.234,56”, „1234.56”.</summary>
    [GeneratedRegex(@"(?<![\d.,])-?(?:\d{1,3}(?:[  .]\d{3})+|\d+)[.,]\d{2}(?!\d)", RegexOptions.CultureInvariant, 250)]
    public static partial Regex KwotaRegex();

    /// <summary>Wszystkie kwoty w linii (znormalizowane), w kolejności występowania.</summary>
    public static IReadOnlyList<decimal> Kwoty(string linia)
    {
        var wynik = new List<decimal>();
        try
        {
            foreach (Match m in KwotaRegex().Matches(linia))
            {
                if (ParsujKwote(m.Value) is { } k)
                {
                    wynik.Add(k);
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // niezaufany tekst: przerwane dopasowanie = brak kwot w tej linii
        }

        return wynik;
    }

    public static decimal? ParsujKwote(string? tekst)
    {
        if (string.IsNullOrWhiteSpace(tekst))
        {
            return null;
        }

        var s = tekst.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        var przecinek = s.LastIndexOf(',');
        var kropka = s.LastIndexOf('.');
        var separator = Math.Max(przecinek, kropka);
        if (separator < 0)
        {
            s = s.Replace(".", string.Empty, StringComparison.Ordinal);
        }
        else
        {
            var calosci = s[..separator].Replace(".", string.Empty, StringComparison.Ordinal).Replace(",", string.Empty, StringComparison.Ordinal);
            s = calosci + "." + s[(separator + 1)..];
        }

        return decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var wynik) ? wynik : null;
    }

    /// <summary>Kwota jako tekst invariantny z 2 miejscami (<c>1234.50</c>).</summary>
    public static string FormatujKwote(decimal kwota) => kwota.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Walidacja kwoty wpisanej przez użytkownika: kropka dziesiętna, bez separatorów tysięcy, 0–2 miejsca, nieujemna.</summary>
    public static bool KwotaPoprawna(string? tekst, out string znormalizowana)
    {
        znormalizowana = string.Empty;
        if (string.IsNullOrWhiteSpace(tekst))
        {
            return false;
        }

        var s = tekst.Trim();
        if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var k) || k < 0 || k > 999_999_999_999m || decimal.Round(k, 2) != k)
        {
            return false;
        }

        znormalizowana = FormatujKwote(k);
        return true;
    }

    public static string? NormalizujDate(int rok, int miesiac, int dzien)
    {
        if (rok is < 2000 or > 2100 || miesiac is < 1 or > 12 || dzien is < 1 or > 31)
        {
            return null;
        }

        return DateOnly.TryParseExact(
            $"{rok:0000}-{miesiac:00}-{dzien:00}", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;
    }

    public static bool DataPoprawna(string? tekst, out string znormalizowana)
    {
        znormalizowana = string.Empty;
        if (!DateOnly.TryParseExact(tekst, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) || d.Year is < 2000 or > 2100)
        {
            return false;
        }

        znormalizowana = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return true;
    }

    public static bool NipPoprawny(string? tekst, out string znormalizowany)
    {
        var nip = Nip.Create(tekst);
        znormalizowany = nip.IsSuccess ? nip.Value.Value : string.Empty;
        return nip.IsSuccess;
    }

    public static bool IbanPoprawny(string? tekst, out string znormalizowany)
    {
        var iban = Iban.Create(tekst);
        znormalizowany = iban.IsSuccess ? iban.Value.Value : string.Empty;
        return iban.IsSuccess;
    }

    public static bool WalutaPoprawna(string? tekst, out string znormalizowana)
    {
        znormalizowana = tekst?.Trim().ToUpperInvariant() ?? string.Empty;
        return znormalizowana.Length == 3 && znormalizowana.All(char.IsAsciiLetterUpper);
    }

    /// <summary>Skraca fragment źródłowy do bezpiecznej długości (bez znaków sterujących) — trafia do szkicu i do UI.</summary>
    public static string Fragment(string tekst, int max = 120)
    {
        var bez = new string(tekst.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return bez.Length <= max ? bez : bez[..max];
    }
}
