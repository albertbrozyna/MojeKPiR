using MojeKpir.Application.Raporty;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana.Formaty;

/// <summary>
/// CSV: odczyt z konfigurowalnym separatorem, kodowaniem (wykrywanym), pominięciem wierszy i nagłówkiem. Zapis przez eksporter raportów <c>csv</c>
/// (UTF-8 z BOM, <c>;</c>, przecinek dziesiętny, ochrona przed wstrzyknięciem formuł — ADR-050), więc plik z eksportu wraca do importu bez zmian.
/// </summary>
public sealed class CsvExchangeFormat(ReportExporters exporters) : IDataExchangeFormat
{
    public string Code => "csv";

    public string Name => "CSV (tekst rozdzielany)";

    public string ContentType => "text/csv; charset=utf-8";

    public string FileExtension => "csv";

    public bool CanRead => true;

    public bool CanWrite => true;

    public bool InvariantValues => false;

    public bool Recognizes(string? fileName, ReadOnlySpan<byte> content) =>
        fileName is not null && (fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));

    public Result<TabularData> Read(byte[] content, OpcjeFormatu options, WymianaLimits limits)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(limits);
        var text = TextDecoding.Decode(content, options.Kodowanie);
        if (text.IsFailure)
        {
            return text.Error;
        }

        var separator = CsvDialect.Separator(options.Separator, text.Value);
        var parsed = CsvDialect.Parse(text.Value, separator, options.PominWierszy, limits);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        return TabularShaper.Shape(parsed.Value, options.MaNaglowek, limits);
    }

    public Result Write(ExchangeExportData data, Stream destination)
    {
        var exporter = exporters.Find("csv");
        if (exporter is null)
        {
            return Error.Failure("wymiana.eksporter", "Brak eksportera raportów „csv”.");
        }

        exporter.Write(ReportResultMapper.Map(data), new ReportExportInfo(data.Title, data.GeneratedAt), destination);
        return Result.Success();
    }
}

/// <summary>Wspólne kształtowanie tabeli: nagłówek, wyrównanie szerokości wierszy, limit wierszy.</summary>
internal static class TabularShaper
{
    public static Result<TabularData> Shape(List<List<string?>> rows, bool hasHeader, WymianaLimits limits)
    {
        if (rows.Count == 0)
        {
            return Error.Validation("wymiana.pusty_plik", "Plik nie zawiera danych.");
        }

        var width = rows.Max(r => r.Count);
        if (width > limits.MaxColumns)
        {
            return Error.Validation("wymiana.za_wiele_kolumn", $"Plik ma więcej niż {limits.MaxColumns} kolumn.");
        }

        IReadOnlyList<string> headers = [];
        var dataRows = rows;
        if (hasHeader)
        {
            headers = [.. rows[0].Select(h => h ?? string.Empty), .. Enumerable.Repeat(string.Empty, width - rows[0].Count)];
            dataRows = rows.Skip(1).ToList();
        }

        var truncated = dataRows.Count > limits.MaxRows;
        if (truncated)
        {
            dataRows = dataRows.Take(limits.MaxRows).ToList();
        }

        IReadOnlyList<IReadOnlyList<string?>> shaped = [.. dataRows.Select(r => (IReadOnlyList<string?>)[.. r, .. Enumerable.Repeat<string?>(null, width - r.Count)])];
        return new TabularData(headers, shaped, width) { Truncated = truncated };
    }
}

/// <summary>Konwersja danych eksportu na wynik raportu — eksport przez istniejące eksportery (<see cref="IReportExporter"/>).</summary>
internal static class ReportResultMapper
{
    public static ReportResult Map(ExchangeExportData data) =>
        new(
            [.. data.Columns.Select(c => new ReportColumn(c.Key, c.Label, c.Type switch
            {
                ExchangeFieldType.Number => ReportColumnType.Number,
                ExchangeFieldType.Bool => ReportColumnType.Bool,
                ExchangeFieldType.Date => ReportColumnType.Date,
                _ => ReportColumnType.Text,
            }))],
            data.Rows,
            data.Truncated);
}
