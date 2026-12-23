using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Wydruki;

namespace MojeKpir.Application.Raporty.Exporters;

/// <summary>Raport jako PDF: tabela z powtarzanym nagłówkiem, orientacja pozioma przy wielu kolumnach (O-12a-2).</summary>
public sealed class PdfReportExporter(IPdfRenderer renderer, TranslationCatalog tlumaczenia) : IReportExporter
{
    private const int KolumnPionowo = 6;

    public string Format => "pdf";

    public string ContentType => "application/pdf";

    public string FileExtension => "pdf";

    public void Write(ReportResult result, ReportExportInfo info, Stream destination)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(info);
        var jezyk = tlumaczenia.DefaultLanguage;
        var paginacja = tlumaczenia.TryGet(jezyk, "wydruk.strona", out var szablon) ? szablon : "{0} / {1}";
        renderer.Renderuj(
            new Wydruk(
                info.Title, jezyk, Wydruk.KolorDomyslny, info.GeneratedAt,
                [
                    new BlokNaglowka(info.Title, null, null),
                    new BlokTabeli(
                        null, [.. result.Columns.Select(k => new KolumnaWydruku(k.Label, k.Type == ReportColumnType.Text ? 2f : 1.2f, Liczbowa(k.Type)))],
                        [.. result.Rows.Select(w => Wiersz(result.Columns, w))], result.Totals is { } sumy ? Wiersz(result.Columns, sumy) : null),
                ],
                null, paginacja, result.Columns.Count > KolumnPionowo),
            destination);
    }

    private static bool Liczbowa(ReportColumnType typ) => typ is ReportColumnType.Whole or ReportColumnType.Number or ReportColumnType.Money;

    // Tekst bez ochrony przed formułami arkusza (dopisałaby apostrof), reszta tak jak w CSV.
    private static IReadOnlyList<string> Wiersz(IReadOnlyList<ReportColumn> kolumny, IReadOnlyList<object?> wartosci) =>
        [.. kolumny.Select((k, i) => i < wartosci.Count ? wartosci[i] is string s ? s : CsvReportExporter.Cell(k.Type, wartosci[i]) : string.Empty)];
}
