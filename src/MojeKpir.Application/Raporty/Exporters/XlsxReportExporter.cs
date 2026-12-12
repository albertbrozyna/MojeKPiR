using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace MojeKpir.Application.Raporty.Exporters;

/// <summary>
/// XLSX pisany ręcznie (minimalny OOXML przez System.IO.Compression, zero zależności — ADR-050). Teksty jako <c>inlineStr</c>
/// (nigdy formuły — odporne na wstrzyknięcia), liczby/kwoty/daty jako komórki typowane z formatem, nagłówek pogrubiony i zamrożony.
/// </summary>
public sealed class XlsxReportExporter : IReportExporter
{
    private const int StyleDefault = 0;
    private const int StyleHeader = 1;
    private const int StyleMoney = 2;
    private const int StyleDate = 3;
    private const int StyleInteger = 4;
    private static readonly DateOnly Epoch = new(1899, 12, 30);

    public string Format => "xlsx";

    public string ContentType => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public string FileExtension => "xlsx";

    public void Write(ReportResult result, ReportExportInfo info, Stream destination)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(destination);
        using var zip = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        Part(zip, "[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""");
        Part(zip, "_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
        Part(zip, "xl/workbook.xml", $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="{Attr(SheetName(info.Title))}" sheetId="1" r:id="rId1"/></sheets></workbook>""");
        Part(zip, "xl/_rels/workbook.xml.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
        Part(zip, "xl/styles.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="5"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/><xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="14" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="1" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs></styleSheet>""");

        var entry = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var xml = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = false });
        const string ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        xml.WriteStartDocument(true);
        xml.WriteStartElement("worksheet", ns);
        xml.WriteStartElement("sheetViews");
        xml.WriteStartElement("sheetView");
        xml.WriteAttributeString("workbookViewId", "0");
        xml.WriteStartElement("pane");
        xml.WriteAttributeString("ySplit", "1");
        xml.WriteAttributeString("topLeftCell", "A2");
        xml.WriteAttributeString("activePane", "bottomLeft");
        xml.WriteAttributeString("state", "frozen");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteStartElement("cols");
        for (var i = 0; i < result.Columns.Count; i++)
        {
            xml.WriteStartElement("col");
            xml.WriteAttributeString("min", (i + 1).ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("max", (i + 1).ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("width", Math.Clamp(result.Columns[i].Label.Length + 4, 12, 40).ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("customWidth", "1");
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        xml.WriteStartElement("sheetData");
        var rowNumber = 1;
        WriteRow(xml, rowNumber++, [.. result.Columns.Select(c => (ReportColumnType.Text, (object?)c.Label))], header: true);
        foreach (var row in result.Rows)
        {
            WriteRow(xml, rowNumber++, [.. result.Columns.Select((c, i) => (c.Type, i < row.Count ? row[i] : null))], header: false);
        }

        if (result.Totals is { } totals)
        {
            WriteRow(xml, rowNumber, [.. result.Columns.Select((c, i) => (c.Type, i < totals.Count ? totals[i] : null))], header: false);
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    public static string ColumnName(int index)
    {
        var name = string.Empty;
        for (var n = index + 1; n > 0; n = (n - 1) / 26)
        {
            name = (char)('A' + ((n - 1) % 26)) + name;
        }

        return name;
    }

    private static void WriteRow(XmlWriter xml, int rowNumber, List<(ReportColumnType Type, object? Value)> cells, bool header)
    {
        xml.WriteStartElement("row");
        xml.WriteAttributeString("r", rowNumber.ToString(CultureInfo.InvariantCulture));
        for (var i = 0; i < cells.Count; i++)
        {
            var (type, value) = cells[i];
            if (value is null)
            {
                continue;
            }

            xml.WriteStartElement("c");
            xml.WriteAttributeString("r", ColumnName(i) + rowNumber.ToString(CultureInfo.InvariantCulture));
            switch (value)
            {
                case decimal m:
                    Style(xml, type == ReportColumnType.Money ? StyleMoney : StyleDefault);
                    xml.WriteElementString("v", m.ToString(CultureInfo.InvariantCulture));
                    break;
                case int or long:
                    Style(xml, StyleInteger);
                    xml.WriteElementString("v", Convert.ToString(value, CultureInfo.InvariantCulture));
                    break;
                case DateOnly d:
                    Style(xml, StyleDate);
                    xml.WriteElementString("v", (d.DayNumber - Epoch.DayNumber).ToString(CultureInfo.InvariantCulture));
                    break;
                case bool b:
                    xml.WriteAttributeString("t", "b");
                    xml.WriteElementString("v", b ? "1" : "0");
                    break;
                default:
                    // Zawsze tekst (inlineStr), nigdy formuła; znaki sterowne niedozwolone w XML są usuwane.
                    if (header)
                    {
                        Style(xml, StyleHeader);
                    }

                    xml.WriteAttributeString("t", "inlineStr");
                    xml.WriteStartElement("is");
                    xml.WriteStartElement("t");
                    xml.WriteAttributeString("xml", "space", null, "preserve");
                    xml.WriteString(Clean(value.ToString() ?? string.Empty));
                    xml.WriteEndElement();
                    xml.WriteEndElement();
                    break;
            }

            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private static void Style(XmlWriter xml, int style)
    {
        if (style != StyleDefault)
        {
            xml.WriteAttributeString("s", style.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static string Clean(string text) =>
        string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var c = source[i];
                span[i] = c < ' ' && c is not ('\t' or '\n' or '\r') ? ' ' : c;
            }
        });

    private static string SheetName(string title)
    {
        var cleaned = new string([.. title.Where(c => c is not ('[' or ']' or ':' or '*' or '?' or '/' or '\\') && c >= ' ')]).Trim();
        return cleaned.Length == 0 ? "Raport" : cleaned[..Math.Min(31, cleaned.Length)];
    }

    private static string Attr(string value) => System.Security.SecurityElement.Escape(value) ?? string.Empty;

    private static void Part(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(new UTF8Encoding(false).GetBytes(content));
    }
}
