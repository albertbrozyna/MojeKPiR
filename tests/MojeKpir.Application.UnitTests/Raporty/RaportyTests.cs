using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Raporty.Exporters;

namespace MojeKpir.Application.UnitTests.Raporty;

public sealed class RaportyTests
{
    private static readonly ReportParameterDefinition[] Definicje =
    [
        new("tekst", "Tekst", ReportParameterType.Text, MaxLength: 5),
        new("liczba", "Liczba", ReportParameterType.Number, Min: 0, Max: 10),
        new("flaga", "Flaga", ReportParameterType.Bool, Default: "false"),
        new("data", "Data", ReportParameterType.Date, Required: true),
        new("wybor", "Wybor", ReportParameterType.Choice, Options: [new("a", "A"), new("b", "B")]),
    ];

    private static ReportResult Przyklad() => new(
        [new("a", "Nazwa", ReportColumnType.Text), new("k", "Kwota", ReportColumnType.Money), new("d", "Data", ReportColumnType.Date), new("b", "Flaga", ReportColumnType.Bool), new("n", "Ile", ReportColumnType.Whole)],
        [
            ["=HYPERLINK(\"http://x\")", 1234.5m, new DateOnly(2026, 12, 12), true, 3],
            ["a;b \"c\"", -1m, null, false, null],
            ["@SUM(A1)", 0.1m, new DateOnly(1900, 1, 1), null, 0],
        ]);

    [Fact]
    public void Binder_parsuje_poprawne_wartosci_i_stosuje_domyslne()
    {
        var wynik = ReportParameterBinder.Bind(Definicje, new Dictionary<string, string?> { ["liczba"] = "2.5", ["data"] = "2026-01-31", ["wybor"] = "b", ["tekst"] = "ab" });
        wynik.IsSuccess.ShouldBeTrue();
        wynik.Value.Number("liczba").ShouldBe(2.5m);
        wynik.Value.Date("data").ShouldBe(new DateOnly(2026, 1, 31));
        wynik.Value.Choice("wybor").ShouldBe("b");
        wynik.Value.Bool("flaga").ShouldBeFalse();
        wynik.Value.Text("tekst").ShouldBe("ab");
    }

    [Theory]
    [InlineData("nieznany", "1")]
    [InlineData("liczba", "abc")]
    [InlineData("liczba", "11")]
    [InlineData("tekst", "za-dlugi")]
    [InlineData("flaga", "moze")]
    [InlineData("data", "31.01.2026")]
    [InlineData("wybor", "c")]
    public void Binder_odrzuca_bledne_wartosci(string klucz, string wartosc)
    {
        var dane = new Dictionary<string, string?> { ["data"] = "2026-01-31", [klucz] = wartosc };
        var wynik = ReportParameterBinder.Bind(Definicje, dane);
        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Code.ShouldBe("raporty.parametry");
    }

    [Fact]
    public void Binder_wymaga_parametrow_obowiazkowych()
    {
        var wynik = ReportParameterBinder.Bind(Definicje, null);
        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Details!.ShouldContainKey("parametry.data");
    }

    [Fact]
    public void Katalog_i_rejestr_eksporterow_wymuszaja_unikalnosc()
    {
        Should.Throw<InvalidOperationException>(() => new ReportExporters([new CsvReportExporter(), new CsvReportExporter()]));
        new ReportExporters([new CsvReportExporter(), new XlsxReportExporter()]).Formats.ShouldBe(["csv", "xlsx"]);
        new ReportExporters([new CsvReportExporter()]).Find("CSV").ShouldNotBeNull();
        Should.Throw<InvalidOperationException>(() => new ReportCatalog([new KontrahenciStub(), new KontrahenciStub()]));
    }

    [Fact]
    public void Csv_ma_BOM_srednik_przecinek_dziesietny_i_chroni_przed_formulami()
    {
        using var ms = new MemoryStream();
        new CsvReportExporter().Write(Przyklad(), new ReportExportInfo("Raport", DateTimeOffset.UnixEpoch), ms);
        var bytes = ms.ToArray();
        bytes[..3].ShouldBe([0xEF, 0xBB, 0xBF]);
        var linie = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        linie[0].ShouldBe("Nazwa;Kwota;Data;Flaga;Ile");
        linie[1].ShouldBe("\"'=HYPERLINK(\"\"http://x\"\")\";1234,50;2026-12-12;tak;3");
        linie[2].ShouldBe("\"a;b \"\"c\"\"\";-1,00;;nie;");
    }

    [Fact]
    public void Csv_prefiksuje_apostrofem_teksty_zaczynajace_sie_od_znakow_formul()
    {
        CsvReportExporter.Escape("=1+1").ShouldBe("'=1+1");
        CsvReportExporter.Escape("+48 123").ShouldBe("'+48 123");
        CsvReportExporter.Escape("-1").ShouldBe("'-1");
        CsvReportExporter.Escape("@SUM(A1)").ShouldBe("'@SUM(A1)");
        CsvReportExporter.Escape("zwykły").ShouldBe("zwykły");
        CsvReportExporter.Escape("a;b").ShouldBe("\"a;b\"");
        CsvReportExporter.Cell(ReportColumnType.Money, -1m).ShouldBe("-1,00");
    }

    [Fact]
    public void Xlsx_to_poprawny_pakiet_z_typowanymi_komorkami_i_bez_formul()
    {
        using var ms = new MemoryStream();
        new XlsxReportExporter().Write(Przyklad(), new ReportExportInfo("Raport: [test]/1", DateTimeOffset.UnixEpoch), ms);
        ms.Position = 0;
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        zip.Entries.Select(e => e.FullName).ShouldBe(["[Content_Types].xml", "_rels/.rels", "xl/workbook.xml", "xl/_rels/workbook.xml.rels", "xl/styles.xml", "xl/worksheets/sheet1.xml"], ignoreOrder: true);
        foreach (var entry in zip.Entries)
        {
            using var stream = entry.Open();
            Should.NotThrow(() => XDocument.Load(stream), entry.FullName);
        }

        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        using var sheetStream = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var sheet = XDocument.Load(sheetStream);
        sheet.Descendants(ns + "f").ShouldBeEmpty("brak formuł");
        var komorki = sheet.Descendants(ns + "c").ToDictionary(c => (string)c.Attribute("r")!);
        komorki["A2"].Attribute("t")!.Value.ShouldBe("inlineStr");
        komorki["A2"].Descendants(ns + "t").Single().Value.ShouldBe("=HYPERLINK(\"http://x\")");
        komorki["B2"].Element(ns + "v")!.Value.ShouldBe("1234.5");
        komorki["B2"].Attribute("s")!.Value.ShouldBe("2");
        komorki["C2"].Element(ns + "v")!.Value.ShouldBe("46368");
        komorki["D2"].Attribute("t")!.Value.ShouldBe("b");
        komorki["E2"].Element(ns + "v")!.Value.ShouldBe("3");
        komorki.ContainsKey("C3").ShouldBeFalse("null = pusta komórka");
        using var workbook = zip.GetEntry("xl/workbook.xml")!.Open();
        XDocument.Load(workbook).Descendants(ns + "sheet").Single().Attribute("name")!.Value.ShouldBe("Raport test1");
        XlsxReportExporter.ColumnName(0).ShouldBe("A");
        XlsxReportExporter.ColumnName(26).ShouldBe("AA");
    }

    private sealed class KontrahenciStub : IReportDefinition
    {
        public string Code => "x";

        public string Name => "x";

        public string Description => "x";

        public string? RequiredPermission => null;

        public IReadOnlyList<ReportParameterDefinition> Parameters => [];

        public Task<MojeKpir.Domain.SharedKernel.Results.Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
