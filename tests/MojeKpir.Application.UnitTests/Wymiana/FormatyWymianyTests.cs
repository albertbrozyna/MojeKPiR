using System.IO.Compression;
using System.Text;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Raporty.Exporters;
using MojeKpir.Application.Wymiana;
using MojeKpir.Application.Wymiana.Formaty;
using MojeKpir.Infrastructure.Wymiana;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.UnitTests.Wymiana;

/// <summary>Formaty wymiany (CSV, JSON, XLSX) na danych syntetycznych: poprawne wejścia, kodowania, limity i ataki (zip/xml-bomba, DTD, wstrzyknięcie formuł).</summary>
public sealed class FormatyWymianyTests
{
    private static readonly WymianaLimits Limity = new(MaxRows: 100, MaxColumns: 20, MaxCellLength: 200, MaxUncompressedBytes: 5 * 1024 * 1024, MaxZipEntries: 20, MaxCompressionRatio: 100);

    private static readonly ReportExporters Eksportery = new([new CsvReportExporter(), new XlsxReportExporter()]);
    private static readonly CsvExchangeFormat Csv = new(Eksportery);
    private static readonly XlsxExchangeFormat Xlsx = new(Eksportery);
    private static readonly JsonExchangeFormat Json = new();

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    private static TabularData Ok(MojeKpir.Domain.SharedKernel.Results.Result<TabularData> r)
    {
        r.IsSuccess.ShouldBeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        return r.Value;
    }

    // ---------- CSV ----------

    [Fact]
    public void Csv_czyta_naglowek_cudzyslowy_nowe_linie_i_puste_komorki()
    {
        var dane = Ok(Csv.Read(Utf8("Nazwa;Uwagi;Tel\r\n\"ACME; \"\"Sp.\"\"\";\"linia1\nlinia2\";\r\nBeta;;123\r\n"), new OpcjeFormatu(), Limity));

        dane.Headers.ShouldBe(["Nazwa", "Uwagi", "Tel"]);
        dane.Rows.Count.ShouldBe(2);
        dane.Rows[0].ShouldBe(["ACME; \"Sp.\"", "linia1\nlinia2", null]);
        dane.Rows[1].ShouldBe(["Beta", null, "123"]);
    }

    [Theory]
    [InlineData(";")]
    [InlineData(",")]
    [InlineData("\t")]
    [InlineData("|")]
    public void Csv_automatycznie_wykrywa_separator(string separator)
    {
        var dane = Ok(Csv.Read(Utf8($"a{separator}b{separator}c\n1{separator}2{separator}3\n"), new OpcjeFormatu(), Limity));

        dane.Headers.ShouldBe(["a", "b", "c"]);
        dane.Rows[0].ShouldBe(["1", "2", "3"]);
    }

    [Fact]
    public void Csv_jawny_separator_nie_dzieli_po_innym_znaku()
    {
        var dane = Ok(Csv.Read(Utf8("a,b;c\n1,2;3\n"), new OpcjeFormatu { Separator = ";" }, Limity));

        dane.Headers.ShouldBe(["a,b", "c"]);
    }

    [Fact]
    public void Csv_wykrywa_windows_1250_i_czyta_polskie_znaki()
    {
        var bajty = CodePagesEncodingProvider.Instance.GetEncoding(1250)!.GetBytes("Nazwa;Miasto\nŁódź Sp. z o.o.;Żółć\n");

        var dane = Ok(Csv.Read(bajty, new OpcjeFormatu(), Limity));

        dane.Rows[0].ShouldBe(["Łódź Sp. z o.o.", "Żółć"]);
        TextDecoding.Detect(bajty).ShouldBe("windows-1250");
    }

    [Fact]
    public void Csv_jawny_utf8_odrzuca_niepoprawne_bajty_a_bom_jest_usuwany()
    {
        var zle = CodePagesEncodingProvider.Instance.GetEncoding(1250)!.GetBytes("a;b\nŁ;ż\n");
        Csv.Read(zle, new OpcjeFormatu { Kodowanie = "utf-8" }, Limity).Error.Code.ShouldBe("wymiana.kodowanie");

        var zBom = Ok(Csv.Read([0xEF, 0xBB, 0xBF, .. Utf8("Nazwa;X\nA;B\n")], new OpcjeFormatu(), Limity));
        zBom.Headers[0].ShouldBe("Nazwa");
        TextDecoding.Detect([0xEF, 0xBB, 0xBF, 0x41]).ShouldBe("utf-8");
    }

    [Fact]
    public void Csv_pomija_wiersze_i_obsluguje_brak_naglowka()
    {
        var dane = Ok(Csv.Read(Utf8("metadane banku\n\n1;2\n3;4\n"), new OpcjeFormatu { MaNaglowek = false, PominWierszy = 1 }, Limity));

        dane.Headers.ShouldBeEmpty();
        dane.Rows.Count.ShouldBe(2);
        dane.Rows[1].ShouldBe(["3", "4"]);
    }

    [Fact]
    public void Csv_odwraca_ochrone_przed_formulami_z_eksportu()
    {
        var dane = Ok(Csv.Read(Utf8("a\n'=SUM(A1)\n'+48 123\n'zwykly\n"), new OpcjeFormatu(), Limity));

        dane.Rows.Select(r => r[0]).ShouldBe(["=SUM(A1)", "+48 123", "'zwykly"]);
    }

    [Fact]
    public void Csv_limity_wierszy_kolumn_i_dlugosci_komorki_oraz_niezamkniety_cudzyslow()
    {
        var wiele = "a\n" + string.Concat(Enumerable.Range(0, 150).Select(i => $"{i}\n"));
        Ok(Csv.Read(Utf8(wiele), new OpcjeFormatu(), Limity)).Truncated.ShouldBeTrue();

        Csv.Read(Utf8(string.Join(';', Enumerable.Range(0, 30)) + "\n1\n"), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.za_wiele_kolumn");
        Csv.Read(Utf8("a\n" + new string('x', 500) + "\n"), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.komorka_za_dluga");
        Csv.Read(Utf8("a\n\"x" + new string('y', 500) + "\"\n"), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.komorka_za_dluga");
        Csv.Read(Utf8("a\n\"nie zamkniete\n"), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.csv.cudzyslow");
        Csv.Read(Utf8("\n\n"), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.pusty_plik");
    }

    private static ExchangeExportData Dane(params object?[][] wiersze) => new(
        "kontrahenci", "Kontrahenci",
        [new("nazwa", "Nazwa", ExchangeFieldType.Text), new("adres.ulica", "Ulica", ExchangeFieldType.Text), new("dostawca", "Dostawca", ExchangeFieldType.Bool),
         new("termin", "Termin", ExchangeFieldType.Number), new("data", "Data", ExchangeFieldType.Date)],
        [.. wiersze.Select(w => (IReadOnlyList<object?>)w)], new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Csv_eksport_chroni_przed_wstrzyknieciem_formul_i_wraca_do_importu()
    {
        using var ms = new MemoryStream();
        Csv.Write(Dane(["=HYPERLINK(\"http://zlosliwy\")", "+48 22; ul. Długa", true, 14m, new DateOnly(2026, 1, 31)], ["@SUM(1)", null, false, null, null]), ms).IsSuccess.ShouldBeTrue();
        var tekst = Encoding.UTF8.GetString(ms.ToArray());

        tekst.ShouldContain("'=HYPERLINK");
        tekst.ShouldContain("'@SUM(1)");
        tekst.ShouldNotContain(";=HYPERLINK");

        var wroc = Ok(Csv.Read(ms.ToArray(), new OpcjeFormatu(), Limity));
        wroc.Rows[0][0].ShouldBe("=HYPERLINK(\"http://zlosliwy\")");
        wroc.Rows[0][1].ShouldBe("+48 22; ul. Długa");
        wroc.Rows[1][0].ShouldBe("@SUM(1)");
    }

    // ---------- JSON ----------

    [Fact]
    public void Json_zapis_i_odczyt_zachowuja_zagniezdzenie_typy_i_encje()
    {
        using var ms = new MemoryStream();
        Json.Write(Dane(["ACME \"X\"", "Długa 1", true, 14m, new DateOnly(2026, 1, 31)], ["Beta", null, false, null, null]), ms).IsSuccess.ShouldBeTrue();
        var tekst = Encoding.UTF8.GetString(ms.ToArray());
        tekst.ShouldContain("\"schemat\": \"mojekpir.wymiana\"");
        tekst.ShouldContain("\"wersja\": 1");
        tekst.ShouldContain("\"adres\": {");
        tekst.ShouldContain("\"data\": \"2026-01-31\"");

        var dane = Ok(Json.Read(ms.ToArray(), new OpcjeFormatu(), Limity));

        dane.EntityCode.ShouldBe("kontrahenci");
        dane.Headers.ShouldBe(["nazwa", "adres.ulica", "dostawca", "termin", "data"]);
        dane.Rows[0].ShouldBe(["ACME \"X\"", "Długa 1", "true", "14", "2026-01-31"]);
        dane.Rows[1].ShouldBe(["Beta", null, "false", null, null]);
    }

    [Fact]
    public void Json_akceptuje_gola_tablice_i_odrzuca_zle_schematy()
    {
        Ok(Json.Read(Utf8("""[{"nazwa":"A","pw":{"kolor":"red"}},{"nazwa":"B"}]"""), new OpcjeFormatu(), Limity)).Headers.ShouldBe(["nazwa", "pw.kolor"]);

        Json.Read(Utf8("""{"schemat":"inny","wersja":1,"rekordy":[]}"""), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.json.schemat");
        Json.Read(Utf8("""{"schemat":"mojekpir.wymiana","wersja":2,"rekordy":[{"a":1}]}"""), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.json.wersja");
        Json.Read(Utf8("""{"schemat":"mojekpir.wymiana","wersja":1}"""), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.json.rekordy");
        Json.Read(Utf8("""[1,2]"""), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.json.rekord");
        Json.Read(Utf8("""[{"a":[1,2]}]"""), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.json.tablica");
        Json.Read(Utf8("""[{"a":{"b":{"c":{"d":{"e":1}}}}}]"""), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.json.glebokosc");
        Json.Read(Utf8("""{"nie json"""), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.json.niepoprawny");
        Json.Read(Utf8("\"tekst\""), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.json.struktura");
        Json.Read(Utf8("[]"), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.pusty_plik");
    }

    [Fact]
    public void Json_limity_wierszy_kolumn_i_komorki()
    {
        var rekordy = string.Join(',', Enumerable.Range(0, 150).Select(i => $"{{\"a\":{i}}}"));
        Ok(Json.Read(Utf8($"[{rekordy}]"), new OpcjeFormatu(), Limity)).Truncated.ShouldBeTrue();

        var kolumny = string.Join(',', Enumerable.Range(0, 30).Select(i => $"\"k{i}\":1"));
        Json.Read(Utf8($"[{{{kolumny}}}]"), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.za_wiele_kolumn");
        Json.Read(Utf8($"[{{\"a\":\"{new string('x', 500)}\"}}]"), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.komorka_za_dluga");
    }

    // ---------- XLSX ----------

    [Fact]
    public void Xlsx_zapis_przez_eksporter_raportow_i_odczyt_wracaja_do_tych_samych_wartosci()
    {
        using var ms = new MemoryStream();
        Xlsx.Write(Dane(["=cmd|' /C calc'!A0", "Długa", true, 14.5m, new DateOnly(2026, 1, 31)], ["Beta", null, false, null, null]), ms).IsSuccess.ShouldBeTrue();

        var dane = Ok(Xlsx.Read(ms.ToArray(), new OpcjeFormatu { FormatDaty = "dd.MM.yyyy", SeparatorDziesietny = "," }, Limity));

        dane.Headers.ShouldBe(["Nazwa", "Ulica", "Dostawca", "Termin", "Data"]);
        dane.Rows[0][0].ShouldBe("=cmd|' /C calc'!A0");
        dane.Rows[0][3].ShouldBe("14,5");
        dane.Rows[0][4].ShouldBe("31.01.2026");
        dane.Rows[1][0].ShouldBe("Beta");
        dane.Rows[1][1].ShouldBeNull();
    }

    private static byte[] Zip(IEnumerable<(string Path, string Content)> parts, CompressionLevel level = CompressionLevel.Optimal)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in parts)
            {
                using var w = new StreamWriter(zip.CreateEntry(path, level).Open(), new UTF8Encoding(false));
                w.Write(content);
            }
        }

        return ms.ToArray();
    }

    private static IEnumerable<(string, string)> Szkielet(string arkusz, string? wspolne = null, string? style = null)
    {
        yield return ("xl/workbook.xml", """<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Dane" sheetId="1" r:id="rId1"/><sheet name="Drugi" sheetId="2" r:id="rId2"/></sheets></workbook>""");
        yield return ("xl/_rels/workbook.xml.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="x" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="x" Target="worksheets/sheet2.xml"/></Relationships>""");
        yield return ("xl/worksheets/sheet1.xml", arkusz);
        yield return ("xl/worksheets/sheet2.xml", """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>Drugi</t></is></c></row><row r="2"><c r="A2" t="inlineStr"><is><t>x</t></is></c></row></sheetData></worksheet>""");
        if (wspolne is not null)
        {
            yield return ("xl/sharedStrings.xml", wspolne);
        }

        if (style is not null)
        {
            yield return ("xl/styles.xml", style);
        }
    }

    private const string Ns = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"";

    [Fact]
    public void Xlsx_czyta_teksty_wspolne_wbudowane_bool_formuly_daty_wg_stylu_i_luki_w_kolumnach()
    {
        var arkusz = $"""
            <worksheet {Ns}><sheetData>
              <row r="1"><c r="A1" t="s"><v>0</v></c><c r="C1" t="s"><v>1</v></c><c r="D1" t="inlineStr"><is><r><t>Da</t></r><r><t>ta</t></r><rPh><t>FON</t></rPh></is></c></row>
              <row r="2"><c r="A2" t="s"><v>2</v></c><c r="C2"><v>12.5</v></c><c r="D2" s="1"><v>46053</v></c><c r="E2" t="b"><v>1</v></c></row>
              <row r="3"><c r="A3"><f>1+1</f><v>2</v></c><c r="B3"><f>SUM(A1:A2)</f></c><c r="C3" t="e"><v>#DIV/0!</v></c></row>
              <row r="4"/>
            </sheetData></worksheet>
            """;
        var wspolne = $"""<sst {Ns}><si><t>Nazwa</t></si><si><r><t>Kol</t></r><r><t>C</t></r></si><si><t xml:space="preserve">ACME </t><rPh sb="0" eb="1"><t>FONETYKA</t></rPh></si></sst>""";
        var style = $"""<styleSheet {Ns}><numFmts count="1"><numFmt numFmtId="164" formatCode="[$-415]dd\ mmmm\ yyyy"/></numFmts><cellXfs count="2"><xf numFmtId="0"/><xf numFmtId="164"/></cellXfs></styleSheet>""";

        var dane = Ok(Xlsx.Read(Zip(Szkielet(arkusz, wspolne, style)), new OpcjeFormatu { FormatDaty = "yyyy-MM-dd", SeparatorDziesietny = "." }, Limity));

        dane.Headers.ShouldBe(["Nazwa", string.Empty, "KolC", "Data", string.Empty]);
        dane.Rows[0][0].ShouldBe("ACME ");
        dane.Rows[0][2].ShouldBe("12.5");
        dane.Rows[0][3].ShouldBe("2026-01-31");
        dane.Rows[0][4].ShouldBe("true");
        dane.Rows[1][0].ShouldBe("2");
        dane.Rows[1][1].ShouldBeNull();
        dane.Rows[1][2].ShouldBeNull();
    }

    [Fact]
    public void Xlsx_wybiera_arkusz_po_nazwie_i_zglasza_nieistniejacy()
    {
        var arkusz = $"""<worksheet {Ns}><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>Pierwszy</t></is></c></row><row r="2"><c r="A2" t="inlineStr"><is><t>1</t></is></c></row></sheetData></worksheet>""";

        Ok(Xlsx.Read(Zip(Szkielet(arkusz)), new OpcjeFormatu { Arkusz = "drugi" }, Limity)).Headers.ShouldBe(["Drugi"]);
        Ok(Xlsx.Read(Zip(Szkielet(arkusz)), new OpcjeFormatu(), Limity)).Headers.ShouldBe(["Pierwszy"]);
        Xlsx.Read(Zip(Szkielet(arkusz)), new OpcjeFormatu { Arkusz = "brak" }, Limity).Error.Code.ShouldBe("wymiana.xlsx.arkusz");
    }

    [Fact]
    public void Xlsx_odrzuca_dtd_xml_bombe_i_encje_zewnetrzne()
    {
        var bomba = $"""<?xml version="1.0"?><!DOCTYPE lolz [<!ENTITY a "aaaaaaaaaa"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;">]><worksheet {Ns}><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>&b;</t></is></c></row></sheetData></worksheet>""";
        Xlsx.Read(Zip(Szkielet(bomba)), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.xlsx.xml");

        var xxe = $"""<?xml version="1.0"?><!DOCTYPE x [<!ENTITY e SYSTEM "file:///etc/passwd">]><worksheet {Ns}><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>&e;</t></is></c></row></sheetData></worksheet>""";
        Xlsx.Read(Zip(Szkielet(xxe)), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.xlsx.xml");
    }

    [Fact]
    public void Xlsx_odrzuca_zip_bombe_zbyt_wiele_wpisow_i_uszkodzone_pliki()
    {
        // 8 MiB zer kompresuje się do kilku KiB (stosunek ≫ 100) — przekracza też limit 5 MiB po rozpakowaniu.
        var bomba = Zip([.. Szkielet($"<worksheet {Ns}><sheetData/></worksheet>"), ("xl/media/zera.bin", new string('\0', 8 * 1024 * 1024))]);
        bomba.Length.ShouldBeLessThan(100 * 1024);
        Xlsx.Read(bomba, new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.xlsx.limit");

        var duzoWpisow = Zip([.. Szkielet($"<worksheet {Ns}><sheetData/></worksheet>"), .. Enumerable.Range(0, 30).Select(i => ($"xl/x{i}.xml", "<a/>"))]);
        Xlsx.Read(duzoWpisow, new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.xlsx.limit");

        Xlsx.Read(Utf8("to nie jest zip"), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.xlsx.uszkodzony");
        Xlsx.Read(Zip([("inny.txt", "x")]), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.xlsx.struktura");
    }

    [Fact]
    public void Xlsx_limity_wierszy_kolumn_i_komorki()
    {
        var wiersze = string.Concat(Enumerable.Range(1, 150).Select(i => $"<row r=\"{i}\"><c r=\"A{i}\"><v>{i}</v></c></row>"));
        Ok(Xlsx.Read(Zip(Szkielet($"<worksheet {Ns}><sheetData>{wiersze}</sheetData></worksheet>")), new OpcjeFormatu(), Limity)).Truncated.ShouldBeTrue();

        var szeroki = $"<worksheet {Ns}><sheetData><row r=\"1\"><c r=\"AAA1\"><v>1</v></c></row></sheetData></worksheet>";
        Xlsx.Read(Zip(Szkielet(szeroki)), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.za_wiele_kolumn");

        var dluga = $"<worksheet {Ns}><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>{new string('x', 500)}</t></is></c></row></sheetData></worksheet>";
        Xlsx.Read(Zip(Szkielet(dluga)), new OpcjeFormatu(), Limity).Error.Code.ShouldBe("wymiana.komorka_za_dluga");
    }

    // ---------- Autodetekcja i rejestry ----------

    [Fact]
    public void Rejestr_rozpoznaje_format_po_rozszerzeniu_i_sygnaturze()
    {
        var rejestr = new RejestrFormatowWymiany([Csv, Json, Xlsx]);

        rejestr.Detect("dane.csv", []).ShouldBe(Csv);
        rejestr.Detect("dane.JSON", []).ShouldBe(Json);
        rejestr.Detect("dane.xlsx", []).ShouldBe(Xlsx);
        rejestr.Detect("bez-rozszerzenia", Utf8("{\"a\":1}")).ShouldBe(Json);
        rejestr.Detect("x", [(byte)'P', (byte)'K', 3, 4]).ShouldBe(Xlsx);
        rejestr.Detect("x", Utf8("nic")).ShouldBeNull();
    }

    [Fact]
    public void Rejestry_odrzucaja_zduplikowane_i_niepoprawne_kody()
    {
        Should.Throw<InvalidOperationException>(() => new RejestrFormatowWymiany([Csv, new CsvExchangeFormat(Eksportery)]));
        Should.Throw<InvalidOperationException>(() => new RejestrEncjiWymiany([new FalszywaEncja("Zly Kod"), new FalszywaEncja("ok")]));
        Should.Throw<InvalidOperationException>(() => new RejestrEncjiWymiany([new FalszywaEncja("ok"), new FalszywaEncja("ok")]));
        new RejestrEncjiWymiany([new FalszywaEncja("ok")]).Find("ok").ShouldNotBeNull();
    }

    private sealed class FalszywaEncja(string kod) : IExchangeEntity
    {
        public string Code => kod;

        public string Name => kod;

        public string ReadPermission => "x.odczyt";

        public string WritePermission => "x.edycja";

        public IReadOnlyList<ExchangeFilter> Filters => [];

        public Task<IReadOnlyList<ExchangeField>> FieldsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ExchangeField>>([]);

        public Task<ExchangeRowCheck> CheckAsync(IReadOnlyDictionary<string, string?> values, ExchangeRowContext context, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MojeKpir.Domain.SharedKernel.Results.Result<ExchangeRowAction>> ApplyAsync(IReadOnlyDictionary<string, string?> values, ExchangeRowContext context, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MojeKpir.Domain.SharedKernel.Results.Result<ExchangeExportData>> ExportAsync(ExchangeExportRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
