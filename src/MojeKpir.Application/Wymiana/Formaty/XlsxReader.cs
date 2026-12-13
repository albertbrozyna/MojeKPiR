using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana.Formaty;

/// <summary>
/// Minimalny czytnik XLSX (OOXML) dla prostych arkuszy: wartości komórek (teksty wspólne i wbudowane, liczby, daty wg stylu, bool), bez formuł (czytana
/// jest wyłącznie zapisana wartość), bez makr i zasobów zewnętrznych. Plik pochodzi z zewnątrz, więc:
/// zip-bomba — limit liczby wpisów, łącznego rozmiaru po rozpakowaniu (liczonego z faktycznie odczytanych bajtów, nie z nagłówków) i stosunku kompresji;
/// xml-bomba — DTD zabronione, brak resolvera, limit znaków dokumentu, zero rozwijania encji; ścieżki wpisów nie są używane do zapisu na dysku.
/// </summary>
internal static class XlsxReader
{
    private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly DateTime Epoch = new(1899, 12, 30, 0, 0, 0, DateTimeKind.Unspecified);

    public static Result<List<List<string?>>> ReadSheet(byte[] content, OpcjeFormatu options, WymianaLimits limits)
    {
        try
        {
            using var stream = new MemoryStream(content, false);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
            var guard = Guard(zip, limits);
            if (guard is not null)
            {
                return guard;
            }

            var budget = new Budget(limits.MaxUncompressedBytes);
            var workbook = Open(zip, "xl/workbook.xml", budget);
            if (workbook is null)
            {
                return Error.Validation("wymiana.xlsx.struktura", "To nie jest poprawny plik XLSX (brak xl/workbook.xml).");
            }

            var sheetPath = ResolveSheet(zip, workbook, options.Arkusz, budget);
            if (sheetPath.IsFailure)
            {
                return sheetPath.Error;
            }

            var shared = ReadSharedStrings(zip, budget, limits);
            if (shared.IsFailure)
            {
                return shared.Error;
            }

            var styles = ReadDateStyles(zip, budget);
            var sheet = Open(zip, sheetPath.Value, budget);
            return sheet is null
                ? Error.Validation("wymiana.xlsx.struktura", "Nie znaleziono arkusza w pliku XLSX.")
                : ReadRows(sheet, shared.Value, styles, options, limits);
        }
        catch (InvalidDataException)
        {
            return Error.Validation("wymiana.xlsx.uszkodzony", "Plik XLSX jest uszkodzony albo nie jest archiwum OOXML.");
        }
        catch (XmlException)
        {
            return Error.Validation("wymiana.xlsx.xml", "Plik XLSX zawiera niepoprawny lub niedozwolony XML.");
        }
        catch (LimitExceededException ex)
        {
            return Error.Validation("wymiana.xlsx.limit", ex.Message);
        }
    }

    private static Error? Guard(ZipArchive zip, WymianaLimits limits)
    {
        if (zip.Entries.Count > limits.MaxZipEntries)
        {
            return Error.Validation("wymiana.xlsx.limit", $"Archiwum XLSX ma zbyt wiele wpisów (limit {limits.MaxZipEntries}).");
        }

        long total = 0;
        foreach (var e in zip.Entries)
        {
            total += e.Length;
            if (total > limits.MaxUncompressedBytes)
            {
                return Error.Validation("wymiana.xlsx.limit", "Archiwum XLSX po rozpakowaniu przekracza dozwolony rozmiar.");
            }

            if (e.CompressedLength > 0 && e.Length / e.CompressedLength > limits.MaxCompressionRatio && e.Length > 1024 * 1024)
            {
                return Error.Validation("wymiana.xlsx.limit", "Archiwum XLSX ma podejrzanie wysoki stopień kompresji.");
            }
        }

        return null;
    }

    private sealed class LimitExceededException(string message) : Exception(message);

    private sealed class Budget(long limit)
    {
        private long _used;

        public void Take(long bytes)
        {
            _used += bytes;
            if (_used > limit)
            {
                throw new LimitExceededException("Archiwum XLSX po rozpakowaniu przekracza dozwolony rozmiar.");
            }
        }
    }

    /// <summary>Strumień z twardym limitem faktycznie odczytanych bajtów (nagłówki zip mogą kłamać).</summary>
    private sealed class CountingStream(Stream inner, Budget budget) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = inner.Read(buffer, offset, count);
            budget.Take(n);
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private static XmlReader? Open(ZipArchive zip, string path, Budget budget)
    {
        var entry = zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, path, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            return null;
        }

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 200_000_000,
            MaxCharactersFromEntities = 0,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = true,
        };
        return XmlReader.Create(new CountingStream(entry.Open(), budget), settings);
    }

    private static Result<string> ResolveSheet(ZipArchive zip, XmlReader workbook, string? wanted, Budget budget)
    {
        string? rid = null;
        string? first = null;
        using (workbook)
        {
            while (workbook.Read())
            {
                if (workbook is { NodeType: XmlNodeType.Element, LocalName: "sheet" })
                {
                    var name = workbook.GetAttribute("name");
                    var id = workbook.GetAttribute("id", RelNs);
                    first ??= id;
                    if (!string.IsNullOrEmpty(wanted) && string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        rid = id;
                    }
                }
            }
        }

        rid ??= string.IsNullOrEmpty(wanted) ? first : null;
        if (rid is null)
        {
            return Error.Validation("wymiana.xlsx.arkusz", string.IsNullOrEmpty(wanted) ? "Plik XLSX nie zawiera arkuszy." : $"Nie znaleziono arkusza „{wanted}”.");
        }

        var rels = Open(zip, "xl/_rels/workbook.xml.rels", budget);
        if (rels is null)
        {
            return Error.Validation("wymiana.xlsx.struktura", "Brak relacji skoroszytu (xl/_rels/workbook.xml.rels).");
        }

        using (rels)
        {
            while (rels.Read())
            {
                if (rels is { NodeType: XmlNodeType.Element, LocalName: "Relationship" } && rels.GetAttribute("Id") == rid && rels.GetAttribute("Target") is { } target
                    && !string.Equals(rels.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase))
                {
                    return target.StartsWith('/') ? target[1..] : "xl/" + target;
                }
            }
        }

        return Error.Validation("wymiana.xlsx.struktura", "Nie znaleziono celu relacji arkusza.");
    }

    private static Result<List<string>> ReadSharedStrings(ZipArchive zip, Budget budget, WymianaLimits limits)
    {
        var list = new List<string>();
        var reader = Open(zip, "xl/sharedStrings.xml", budget);
        if (reader is null)
        {
            return list;
        }

        using (reader)
        {
            var maxStrings = limits.MaxRows * limits.MaxColumns;
            while (reader.Read())
            {
                if (reader is { NodeType: XmlNodeType.Element, LocalName: "si" })
                {
                    if (list.Count >= maxStrings)
                    {
                        return Error.Validation("wymiana.xlsx.limit", "Zbyt wiele tekstów wspólnych w pliku XLSX.");
                    }

                    var text = ReadText(reader, "si", limits.MaxCellLength);
                    if (text is null)
                    {
                        return Error.Validation("wymiana.komorka_za_dluga", $"Komórka przekracza {limits.MaxCellLength} znaków.");
                    }

                    list.Add(text);
                }
            }
        }

        return list;
    }

    /// <summary>
    /// Tekst z elementu <c>si</c>/<c>is</c>: sklejone <c>t</c> (z pominięciem podpowiedzi fonetycznych <c>rPh</c>); <c>null</c> przy przekroczeniu limitu.
    /// Po zakończeniu czytnik stoi na końcu elementu (albo na elemencie pustym).
    /// </summary>
    private static string? ReadText(XmlReader reader, string endElement, int maxLength)
    {
        var sb = new StringBuilder();
        if (reader.IsEmptyElement)
        {
            return string.Empty;
        }

        var depth = reader.Depth;
        var inPhonetic = 0;
        var more = reader.Read();
        while (more && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth && reader.LocalName == endElement))
        {
            if (reader is { NodeType: XmlNodeType.Element, LocalName: "rPh" } && !reader.IsEmptyElement)
            {
                inPhonetic++;
            }
            else if (reader is { NodeType: XmlNodeType.EndElement, LocalName: "rPh" })
            {
                inPhonetic--;
            }
            else if (reader is { NodeType: XmlNodeType.Element, LocalName: "t" } && !reader.IsEmptyElement)
            {
                var part = reader.ReadElementContentAsString();
                if (inPhonetic == 0)
                {
                    sb.Append(part);
                    if (sb.Length > maxLength)
                    {
                        return null;
                    }
                }

                // ReadElementContentAsString stoi już na kolejnym węźle — nie wolno go pominąć.
                more = !reader.EOF;
                continue;
            }

            more = reader.Read();
        }

        return sb.ToString();
    }

    private static readonly HashSet<int> BuiltinDateFormats = [14, 15, 16, 17, 18, 19, 20, 21, 22, 45, 46, 47];

    /// <summary>Indeksy stylów (<c>cellXfs</c>) formatujące datę — liczby w takich komórkach są datami seryjnymi.</summary>
    private static HashSet<int> ReadDateStyles(ZipArchive zip, Budget budget)
    {
        var result = new HashSet<int>();
        var reader = Open(zip, "xl/styles.xml", budget);
        if (reader is null)
        {
            return result;
        }

        var custom = new Dictionary<int, string>();
        using (reader)
        {
            var inXfs = false;
            var index = 0;
            while (reader.Read())
            {
                if (reader is { NodeType: XmlNodeType.Element, LocalName: "numFmt" } && int.TryParse(reader.GetAttribute("numFmtId"), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                {
                    custom[id] = reader.GetAttribute("formatCode") ?? string.Empty;
                }
                else if (reader is { NodeType: XmlNodeType.Element, LocalName: "cellXfs" })
                {
                    inXfs = true;
                }
                else if (reader is { NodeType: XmlNodeType.EndElement, LocalName: "cellXfs" })
                {
                    inXfs = false;
                }
                else if (inXfs && reader is { NodeType: XmlNodeType.Element, LocalName: "xf" })
                {
                    if (int.TryParse(reader.GetAttribute("numFmtId"), NumberStyles.None, CultureInfo.InvariantCulture, out var fmt)
                        && (BuiltinDateFormats.Contains(fmt) || (custom.TryGetValue(fmt, out var code) && LooksLikeDate(code))))
                    {
                        result.Add(index);
                    }

                    index++;
                }
            }
        }

        return result;
    }

    private static bool LooksLikeDate(string code)
    {
        var inQuote = false;
        var inBracket = false;
        foreach (var c in code)
        {
            if (c == '"')
            {
                inQuote = !inQuote;
            }
            else if (!inQuote && c == '[')
            {
                inBracket = true;
            }
            else if (!inQuote && c == ']')
            {
                inBracket = false;
            }
            else if (!inQuote && !inBracket && char.ToLowerInvariant(c) is 'y' or 'd')
            {
                return true;
            }
        }

        return false;
    }

    private static Result<List<List<string?>>> ReadRows(XmlReader sheet, List<string> shared, HashSet<int> dateStyles, OpcjeFormatu options, WymianaLimits limits)
    {
        var rows = new List<List<string?>>();
        var skipped = 0;
        using (sheet)
        {
            while (sheet.Read())
            {
                if (sheet is not { NodeType: XmlNodeType.Element, LocalName: "row" })
                {
                    continue;
                }

                var cells = new List<string?>();
                if (!sheet.IsEmptyElement)
                {
                    var rowDepth = sheet.Depth;
                    while (sheet.Read() && !(sheet.NodeType == XmlNodeType.EndElement && sheet.Depth == rowDepth))
                    {
                        if (sheet is not { NodeType: XmlNodeType.Element, LocalName: "c" })
                        {
                            continue;
                        }

                        var column = ColumnIndex(sheet.GetAttribute("r"), cells.Count);
                        if (column < 0 || column >= limits.MaxColumns)
                        {
                            return Error.Validation("wymiana.za_wiele_kolumn", $"Plik ma więcej niż {limits.MaxColumns} kolumn.");
                        }

                        var type = sheet.GetAttribute("t");
                        _ = int.TryParse(sheet.GetAttribute("s"), NumberStyles.None, CultureInfo.InvariantCulture, out var style);
                        var value = ReadCell(sheet, type, shared, dateStyles.Contains(style), options, limits.MaxCellLength);
                        if (value.IsFailure)
                        {
                            return value.Error;
                        }

                        while (cells.Count <= column)
                        {
                            cells.Add(null);
                        }

                        cells[column] = string.IsNullOrEmpty(value.Value) ? null : value.Value;
                    }
                }

                if (cells.All(c => c is null))
                {
                    continue;
                }

                if (skipped < options.PominWierszy)
                {
                    skipped++;
                    continue;
                }

                rows.Add(cells);
                if (rows.Count > limits.MaxRows + 1)
                {
                    break;
                }
            }
        }

        return rows;
    }

    private static int ColumnIndex(string? reference, int fallback)
    {
        if (string.IsNullOrEmpty(reference))
        {
            return fallback;
        }

        var index = 0;
        var letters = 0;
        foreach (var ch in reference)
        {
            if (ch is >= 'A' and <= 'Z')
            {
                index = (index * 26) + (ch - 'A' + 1);
                letters++;
                if (letters > 3)
                {
                    return -1;
                }
            }
            else
            {
                break;
            }
        }

        return letters == 0 ? fallback : index - 1;
    }

    private static Result<string?> ReadCell(XmlReader reader, string? type, List<string> shared, bool isDate, OpcjeFormatu options, int maxLength)
    {
        if (reader.IsEmptyElement)
        {
            return Result<string?>.Success(null);
        }

        var depth = reader.Depth;
        string? raw = null;
        string? inline = null;
        var more = reader.Read();
        while (more && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader is { NodeType: XmlNodeType.Element, LocalName: "v" } && !reader.IsEmptyElement)
            {
                raw = reader.ReadElementContentAsString();
                more = !reader.EOF;
                continue;
            }

            if (reader is { NodeType: XmlNodeType.Element, LocalName: "is" })
            {
                inline = ReadText(reader, "is", maxLength);
                if (inline is null)
                {
                    return Error.Validation("wymiana.komorka_za_dluga", $"Komórka przekracza {maxLength} znaków.");
                }
            }

            more = reader.Read();
        }

        if (type == "inlineStr")
        {
            return Result<string?>.Success(inline);
        }

        if (raw is null)
        {
            return Result<string?>.Success(null);
        }

        switch (type)
        {
            case "s":
                return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var i) && i >= 0 && i < shared.Count
                    ? Result<string?>.Success(shared[i])
                    : Error.Validation("wymiana.xlsx.struktura", "Niepoprawny indeks tekstu wspólnego.");
            case "b":
                return Result<string?>.Success(raw == "1" ? "true" : "false");
            case "e":
                return Result<string?>.Success(null);
            case "str":
                return Result<string?>.Success(raw.Length > maxLength ? null : raw);
            default:
                if (!decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                {
                    return Result<string?>.Success(raw.Length > maxLength ? null : raw);
                }

                if (isDate)
                {
                    return number is >= 1 and < 2_958_466
                        ? Result<string?>.Success(FormatDate(DateOnly.FromDateTime(Epoch.AddDays((double)Math.Floor(number))), options.FormatDaty))
                        : Result<string?>.Success(raw);
                }

                var text = number.ToString(CultureInfo.InvariantCulture);
                return Result<string?>.Success(options.SeparatorDziesietny == "," ? text.Replace('.', ',') : text);
        }
    }

    private static string FormatDate(DateOnly date, string format) => date.ToString(format, CultureInfo.InvariantCulture);
}
