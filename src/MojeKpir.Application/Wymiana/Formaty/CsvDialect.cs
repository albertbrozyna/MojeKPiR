using System.Text;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Wymiana.Formaty;

/// <summary>Odczyt CSV (RFC 4180): cudzysłowy, zdublowane cudzysłowy, nowe linie w polach; limity wierszy/kolumn/długości komórki; odwrócenie ochrony przed formułami.</summary>
internal static class CsvDialect
{
    public static char Separator(string option, string text)
    {
        switch (option.ToLowerInvariant())
        {
            case ";":
                return ';';
            case ",":
                return ',';
            case "tab":
                return '\t';
            case "|":
                return '|';
            default:
                // Wykrycie: separator najczęstszy w pierwszej niepustej linii (poza cudzysłowami).
                var line = text.AsSpan(0, Math.Min(text.Length, 4096));
                var nl = line.IndexOfAny('\r', '\n');
                if (nl >= 0)
                {
                    line = line[..nl];
                }

                var best = ';';
                var bestCount = -1;
                foreach (var candidate in new[] { ';', ',', '\t', '|' })
                {
                    var count = 0;
                    var quoted = false;
                    foreach (var c in line)
                    {
                        if (c == '"')
                        {
                            quoted = !quoted;
                        }
                        else if (c == candidate && !quoted)
                        {
                            count++;
                        }
                    }

                    if (count > bestCount)
                    {
                        best = candidate;
                        bestCount = count;
                    }
                }

                return best;
        }
    }

    public static Result<List<List<string?>>> Parse(string text, char separator, int skip, WymianaLimits limits)
    {
        var rows = new List<List<string?>>();
        var row = new List<string?>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var wasQuoted = false;
        var skipped = 0;
        var i = 0;
        var n = text.Length;
        var maxRowsWithSkip = limits.MaxRows + 1 + skip;

        Error? Flush(bool endOfRow)
        {
            var value = cell.ToString();
            cell.Clear();
            if (value.Length > limits.MaxCellLength)
            {
                return Error.Validation("wymiana.komorka_za_dluga", $"Komórka przekracza {limits.MaxCellLength} znaków.");
            }

            row.Add(UnescapeFormula(wasQuoted ? value : value.Trim()) is { Length: > 0 } v ? v : null);
            wasQuoted = false;
            if (row.Count > limits.MaxColumns)
            {
                return Error.Validation("wymiana.za_wiele_kolumn", $"Plik ma więcej niż {limits.MaxColumns} kolumn.");
            }

            if (endOfRow)
            {
                if (skipped < skip)
                {
                    skipped++;
                }
                else if (row.Count > 1 || row[0] is not null)
                {
                    rows.Add(row);
                }

                row = [];
            }

            return null;
        }

        while (i < n)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < n && text[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    cell.Append(c);
                    if (cell.Length > limits.MaxCellLength)
                    {
                        return Error.Validation("wymiana.komorka_za_dluga", $"Komórka przekracza {limits.MaxCellLength} znaków.");
                    }
                }
            }
            else if (c == '"' && cell.ToString().Trim().Length == 0)
            {
                cell.Clear();
                inQuotes = true;
                wasQuoted = true;
            }
            else if (c == separator)
            {
                if (Flush(false) is { } e)
                {
                    return e;
                }
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < n && text[i + 1] == '\n')
                {
                    i++;
                }

                if (Flush(true) is { } e)
                {
                    return e;
                }

                if (rows.Count > maxRowsWithSkip)
                {
                    return rows;
                }
            }
            else
            {
                cell.Append(c);
            }

            i++;
        }

        if (inQuotes)
        {
            return Error.Validation("wymiana.csv.cudzyslow", "Plik CSV ma niezamknięty cudzysłów.");
        }

        if (cell.Length > 0 || row.Count > 0)
        {
            if (Flush(true) is { } e)
            {
                return e;
            }
        }

        return rows;
    }

    /// <summary>Eksport CSV dodaje apostrof przed tekstem zaczynającym się od <c>= + - @</c>; przy imporcie tego pliku usuwamy go, by dane wróciły bez zmian.</summary>
    internal static string UnescapeFormula(string value) =>
        value.Length > 1 && value[0] == '\'' && value[1] is '=' or '+' or '-' or '@' or '\t' or '\r' ? value[1..] : value;
}
