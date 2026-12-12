using System.Globalization;
using System.Text;

namespace MojeKpir.Application.Raporty.Exporters;

/// <summary>CSV: UTF-8 z BOM (Excel), separator <c>;</c>, przecinek dziesiętny, ochrona przed wstrzyknięciem formuł (CSV injection).</summary>
public sealed class CsvReportExporter : IReportExporter
{
    public string Format => "csv";

    public string ContentType => "text/csv; charset=utf-8";

    public string FileExtension => "csv";

    public void Write(ReportResult result, ReportExportInfo info, Stream destination)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(destination);
        using var writer = new StreamWriter(destination, new UTF8Encoding(true), 1024, leaveOpen: true) { NewLine = "\r\n" };
        writer.WriteLine(string.Join(';', result.Columns.Select(c => Escape(c.Label))));
        foreach (var row in result.Rows)
        {
            writer.WriteLine(string.Join(';', result.Columns.Select((c, i) => Cell(c.Type, i < row.Count ? row[i] : null))));
        }

        if (result.Totals is { } totals)
        {
            writer.WriteLine(string.Join(';', result.Columns.Select((c, i) => Cell(c.Type, i < totals.Count ? totals[i] : null))));
        }
    }

    public static string Cell(ReportColumnType type, object? value) => value switch
    {
        null => string.Empty,
        string s => Escape(s),
        bool b => b ? "tak" : "nie",
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        decimal m => (type == ReportColumnType.Money ? m.ToString("0.00", CultureInfo.InvariantCulture) : m.ToString(CultureInfo.InvariantCulture)).Replace('.', ','),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => Escape(value.ToString() ?? string.Empty),
    };

    /// <summary>Tekst zaczynający się od <c>= + - @</c>, tabulacji lub CR dostaje apostrof (Excel nie wykona go jak formuły); cudzysłowy i separatory są ujęte w cudzysłów.</summary>
    public static string Escape(string text)
    {
        var safe = text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + text : text;
        return safe.Contains(';', StringComparison.Ordinal) || safe.Contains('"', StringComparison.Ordinal) || safe.Contains('\n', StringComparison.Ordinal) || safe.Contains('\r', StringComparison.Ordinal)
            ? "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : safe;
    }
}
