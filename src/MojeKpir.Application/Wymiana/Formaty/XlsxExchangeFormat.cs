using MojeKpir.Application.Raporty;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana.Formaty;

/// <summary>
/// XLSX: odczyt prostego arkusza ręcznie napisanym czytnikiem OOXML (<see cref="XlsxReader"/>, bez zależności; limity zip-bomby/xml-bomby, bez formuł,
/// bez zasobów zewnętrznych), zapis przez eksporter raportów <c>xlsx</c> (teksty jako <c>inlineStr</c> — nigdy formuły).
/// </summary>
public sealed class XlsxExchangeFormat(ReportExporters exporters) : IDataExchangeFormat
{
    public string Code => "xlsx";

    public string Name => "Excel (XLSX)";

    public string ContentType => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public string FileExtension => "xlsx";

    public bool CanRead => true;

    public bool CanWrite => true;

    public bool InvariantValues => false;

    public bool Recognizes(string? fileName, ReadOnlySpan<byte> content) =>
        (fileName?.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) ?? false) || (content.Length >= 4 && content[0] == 'P' && content[1] == 'K' && content[2] == 3 && content[3] == 4);

    public Result<TabularData> Read(byte[] content, OpcjeFormatu options, WymianaLimits limits)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(limits);
        var rows = XlsxReader.ReadSheet(content, options, limits);
        return rows.IsFailure ? rows.Error : TabularShaper.Shape(rows.Value, options.MaNaglowek, limits);
    }

    public Result Write(ExchangeExportData data, Stream destination)
    {
        var exporter = exporters.Find("xlsx");
        if (exporter is null)
        {
            return Error.Failure("wymiana.eksporter", "Brak eksportera raportów „xlsx”.");
        }

        exporter.Write(ReportResultMapper.Map(data), new ReportExportInfo(data.Title, data.GeneratedAt), destination);
        return Result.Success();
    }
}
