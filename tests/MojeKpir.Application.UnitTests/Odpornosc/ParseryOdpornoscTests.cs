using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Xml;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Ocr;
using MojeKpir.Application.Ocr.Extractors;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Raporty.Exporters;
using MojeKpir.Application.Wyciagi.Parsing;
using MojeKpir.Application.Wymiana;
using MojeKpir.Application.Wymiana.Formaty;
using MojeKpir.Domain.Wyciagi;
using MojeKpir.Domain.Wymiana;
using MojeKpir.Infrastructure.Jpk;
using MojeKpir.Infrastructure.PolaWlasne;
using MojeKpir.Infrastructure.Reguly;
using MojeKpir.Infrastructure.Wymiana;

namespace MojeKpir.Application.UnitTests.Odpornosc;

/// <summary>
/// Odporność parserów plików z zewnątrz (O-14a-6): losowe i celowo uszkodzone wejścia dają wynik albo zwykły błąd — nigdy nieobsłużony wyjątek —
/// w ograniczonym czasie i pamięci. Ziarna są stałe, więc wynik jest powtarzalny; dłuższy przebieg: <c>MOJEKPIR_FUZZ=20</c> (mnożnik prób).
/// </summary>
public sealed class ParseryOdpornoscTests
{
    private const int Mb = 1024 * 1024;
    private static readonly int Mnoznik = int.TryParse(Environment.GetEnvironmentVariable("MOJEKPIR_FUZZ"), NumberStyles.None, CultureInfo.InvariantCulture, out var m) ? Math.Clamp(m, 1, 1000) : 1;

    private static readonly WymianaLimits Limity = new(20_000, 200, 10_000, 50L * Mb, 100, 200);
    private static readonly ReportExporters Eksportery = new([new CsvReportExporter(), new XlsxReportExporter()]);

    private static readonly JsonSerializerOptions OpcjeJson = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static readonly RegulaFa Fa = RuleDataSeeder.EmbeddedFiles([typeof(RuleDataSeeder).Assembly])
        .SelectMany(f => JsonDocument.Parse(f.Json).RootElement.EnumerateArray()).Last(r => r.GetProperty("klucz").GetString() == "ksef.fa")
        .GetProperty("wartosc").Deserialize<RegulaFa>(OpcjeJson)!;

    private static readonly SprawdzaniePlikuFa SprawdzanieFa = new(new ServiceCollection().AddJpkInfrastructure().AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
        .BuildServiceProvider().GetRequiredService<IWalidatorXsd>());

    private static readonly MapowanieCsv ProfilCsv = new()
    {
        Separator = ';', FormatDaty = "dd.MM.yyyy", SeparatorDziesietny = ',', KolumnaDataKsiegowania = "Data", KolumnaKwota = "Kwota", KolumnaKontrahent = "Kontrahent",
        KolumnaIban = "Rachunek", KolumnyTytulu = ["Tytul"], KolumnaSaldo = "Saldo",
    };

    private const string Mt940 = ":20:STMT-1\n:25:PL61109010140000071219812874\n:28C:1/1\n:60F:C261201PLN1000,00\n:61:2612021202D100,50NTRFNONREF//BANKREF1\n:86:020?00PRZELEW?20Faktura 1/2026?21za uslugi?32ACME SP Z OO?38PL27114020040000300201355387\n:61:261203C250,00NTRFREF123\n:86:/NAME/Jan/IBAN/PL27114020040000300201355387/REMI/Wplata/EREF/E2E-9\n:62F:C261203PLN1149,50\n-";
    private const string Camt = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:camt.053.001.02\"><BkToCstmrStmt><Stmt><Acct><Id><IBAN>PL61109010140000071219812874</IBAN></Id><Ccy>PLN</Ccy></Acct><Bal><Tp><CdOrPrtry><Cd>OPBD</Cd></CdOrPrtry></Tp><Amt Ccy=\"PLN\">1000.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-12-01</Dt></Dt></Bal><Ntry><Amt Ccy=\"PLN\">100.50</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts>BOOK</Sts><BookgDt><Dt>2026-12-02</Dt></BookgDt><NtryDtls><TxDtls><Amt Ccy=\"PLN\">100.50</Amt><RltdPties><Cdtr><Nm>ACME</Nm></Cdtr></RltdPties><RmtInf><Ustrd>Faktura</Ustrd></RmtInf></TxDtls></NtryDtls></Ntry></Stmt></BkToCstmrStmt></Document>";
    private const string Csv = "Data;Kwota;Kontrahent;Rachunek;Tytul;Saldo\r\n02.12.2026;-1 100,50;\"ACME; SP.\";27 1140 2004 0000 3002 0135 5387;\"za \"\"uslugi\"\"\";899,50\r\n03.12.2026;250,00;Jan;;Wplata;1149,50\r\n";
    private const string Json = "{\"schemat\":\"" + JsonExchangeFormat.SchemaName + "\",\"wersja\":1,\"encja\":\"kontrahenci\",\"rekordy\":[{\"nazwa\":\"ACME\",\"kwota\":1.5,\"x\":null}]}";

    private static readonly string[] Fragmenty =
    [
        "\0", "\uFEFF", "\"", "\"\"", ";", "\r", "\n", "<", ">", "</", "<!--", "<![CDATA[", "]]>", "&#x0;", "&amp;", "&x;", "<!DOCTYPE d [<!ENTITY x \"x\">]>", "xmlns:a=\"b\"",
        "-", "99999999999999999999999999999999", "-0", "1e999", "0,0000000000000000000000000001", "31.02.2026", "991332", ":61:", ":86:", ":60F:C991399PLN,", "?20", "//", "{", "}", "[", "null",
        "\uD800", "😀", "\u0085", "٣", "=cmd|'/C calc'!A0", "NaN", "\\u0000", "\\ud800", "\"x\"", "1.5",
    ];

    public static TheoryData<string> Formaty => ["mt940", "camt053", "csv-wyciag", "csv", "json", "pole", "xlsx", "fa3", "ocr"];

    private static byte[] Utf8(string s) => new UTF8Encoding(false).GetBytes(s);

    private static byte[] Xlsx()
    {
        using var bufor = new MemoryStream();
        var dane = new ExchangeExportData("kontrahenci", "Test", [new ExchangeField("nazwa", "Nazwa", ExchangeFieldType.Text)], [["ACME"], ["Beta"]], DateTimeOffset.UnixEpoch);
        new XlsxExchangeFormat(Eksportery).Write(dane, bufor).IsSuccess.ShouldBeTrue();
        return bufor.ToArray();
    }

    private static string Golden()
    {
        var katalog = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(katalog.FullName, "MojeKpir.slnx")))
        {
            katalog = katalog.Parent ?? throw new InvalidOperationException("Nie znaleziono katalogu repozytorium.");
        }

        return Path.Combine(katalog.FullName, "tests", "MojeKpir.Application.UnitTests", "Ksef", "Golden");
    }

    private static List<byte[]> Wzorce(string format) => format switch
    {
        "mt940" => [Utf8(Mt940)],
        "camt053" => [Utf8(Camt)],
        "csv-wyciag" or "csv" => [Utf8(Csv)],
        "json" or "pole" => [Utf8(Json)],
        "xlsx" => [Xlsx()],
        "fa3" => [.. Directory.EnumerateFiles(Golden(), "*.xml").Order(StringComparer.Ordinal).Select(File.ReadAllBytes)],
        _ => [Utf8("Faktura VAT nr FV/12/2026\nData wystawienia: 01.12.2026\nSprzedawca\nACME Sp. z o.o.\nNIP: 526-025-02-74\nRazem 1 000,00 230,00 1 230,00\nDo zapłaty: 1 230,00 zł\nKonto: PL61 1090 1014 0000 0712 1981 2874")],
    };

    /// <summary>Wywołuje parser tak jak produkcja; <c>true</c> = przyjął dane. Każdy wyjątek poza udokumentowanym jest błędem testu.</summary>
    private static bool Parsuj(string format, byte[] tresc)
    {
        switch (format)
        {
            case "mt940":
                return new Mt940StatementParser().Parsuj(tresc, new ParserOptions(null)).IsSuccess;
            case "camt053":
                return new Camt053StatementParser().Parsuj(tresc, new ParserOptions(null)).IsSuccess;
            case "csv-wyciag":
                return new CsvStatementParser().Parsuj(tresc, new ParserOptions(ProfilCsv)).IsSuccess;
            case "csv":
                return new CsvExchangeFormat(Eksportery).Read(tresc, new OpcjeFormatu(), Limity).IsSuccess;
            case "json":
                return new JsonExchangeFormat().Read(tresc, new OpcjeFormatu(), Limity).IsSuccess;
            case "pole":
                try
                {
                    return FieldNodeJson.Parse(Encoding.UTF8.GetString(tresc)) is not null;
                }
                catch (FormatException)
                {
                    return false; // udokumentowany błąd parsera
                }

            case "xlsx":
                return new XlsxExchangeFormat(Eksportery).Read(tresc, new OpcjeFormatu(), Limity).IsSuccess;
            case "fa3":
                var (dokument, _) = SprawdzanieFa.Sprawdz(tresc, Fa);
                if (dokument is null || !OdczytFa.CzyFaktura(dokument))
                {
                    return false;
                }

                _ = OdczytFa.Odczytaj(dokument, Fa);
                return true;
            default:
                var linie = Encoding.UTF8.GetString(tresc).Split('\n').Select((t, i) => new LiniaOcr(t, new RegionOcr(1, 0.1m, Math.Min(0.99m, i * 0.01m), 0.3m, 0.01m), 1m)).ToList();
                return new ReguliPlExtractor().WyodrebnijAsync(new TekstDokumentu(linie, "test", 1), CancellationToken.None).GetAwaiter().GetResult().Count > 0;
        }
    }

    private static byte[] Uszkodz(Random los, byte[] wzorzec)
    {
        var b = new List<byte>(wzorzec);
        for (var ile = los.Next(1, 6); ile > 0 && b.Count > 0; ile--)
        {
            var i = los.Next(b.Count);
            var n = Math.Min(los.Next(1, 40), b.Count - i);
            switch (los.Next(7))
            {
                case 0:
                    b[i] = (byte)los.Next(256);
                    break;
                case 1:
                    b[i] ^= (byte)(1 << los.Next(8));
                    break;
                case 2:
                    b.RemoveRange(i, n);
                    break;
                case 3:
                    b.InsertRange(i, b.GetRange(i, n));
                    break;
                case 4:
                    b.RemoveRange(i, b.Count - i);
                    break;
                case 5:
                    b.InsertRange(i, Encoding.UTF8.GetBytes(Fragmenty[los.Next(Fragmenty.Length)]));
                    break;
                default:
                    b.InsertRange(los.Next(b.Count), b.GetRange(i, n));
                    break;
            }
        }

        return [.. b];
    }

    /// <summary>Poprawne archiwum z uszkodzoną jedną częścią XML — mutacje samego pliku ZIP rzadko docierają do czytnika arkusza.</summary>
    private static byte[] UszkodzWnetrze(Random los, byte[] xlsx)
    {
        using var bufor = new MemoryStream();
        bufor.Write(xlsx);
        using (var zip = new ZipArchive(bufor, ZipArchiveMode.Update, leaveOpen: true))
        {
            var wpis = zip.Entries[los.Next(zip.Entries.Count)];
            using var s = wpis.Open();
            using var kopia = new MemoryStream();
            s.CopyTo(kopia);
            s.SetLength(0);
            s.Write(Uszkodz(los, kopia.ToArray()));
        }

        return bufor.ToArray();
    }

    /// <summary>Czas liczony hojnie (współdzielona maszyna): chodzi o wykrycie złożoności kwadratowej i pętli, nie o wydajność.</summary>
    private static bool WGranicach(string format, byte[] tresc, TimeSpan czas, long bajty)
    {
        var przed = GC.GetAllocatedBytesForCurrentThread();
        var zegar = Stopwatch.StartNew();
        bool wynik;
        try
        {
            wynik = Parsuj(format, tresc);
        }
        catch (Exception ex)
        {
            throw new Xunit.Sdk.XunitException($"{format}: {ex.GetType().Name} dla wejścia base64 {Convert.ToBase64String(tresc.AsSpan(0, Math.Min(tresc.Length, 6000)))}\n{ex}");
        }

        zegar.Elapsed.ShouldBeLessThan(czas, $"{format}: {tresc.Length} B");
        (GC.GetAllocatedBytesForCurrentThread() - przed).ShouldBeLessThan(bajty, $"{format}: {tresc.Length} B");
        return wynik;
    }

    [Theory]
    [MemberData(nameof(Formaty))]
    public void Uszkodzone_pliki_daja_wynik_albo_zwykly_blad(string format)
    {
        var los = new Random(14_006);
        var wzorce = Wzorce(format);
        wzorce.ShouldAllBe(w => Parsuj(format, w), "wzorzec musi być poprawny — inaczej test sprawdza tylko odrzucanie");
        var przyjete = 0;
        var proby = (format is "fa3" or "ocr" or "xlsx" ? 400 : 3000) * Mnoznik;
        for (var i = 0; i < proby; i++)
        {
            var wzorzec = wzorce[los.Next(wzorce.Count)];
            var plik = format == "xlsx" && i % 4 != 0 ? UszkodzWnetrze(los, wzorzec) : Uszkodz(los, wzorzec);
            przyjete += WGranicach(format, plik, TimeSpan.FromSeconds(10), 64L * Mb) ? 1 : 0;
        }

        przyjete.ShouldBeGreaterThan(0, "część mutacji ma przejść w głąb parsera");
    }

    [Theory]
    [MemberData(nameof(Formaty))]
    public void Losowe_bajty_i_pusty_plik_nie_wywracaja_parsera(string format)
    {
        var los = new Random(14_106);
        byte[][] poczatki = [[], [0xFF, 0xFE], [0xFE, 0xFF], [0xEF, 0xBB, 0xBF]];
        WGranicach(format, [], TimeSpan.FromSeconds(10), 64L * Mb);
        for (var i = 0; i < 300 * Mnoznik; i++)
        {
            var bajty = new byte[los.Next(1, 2000)];
            los.NextBytes(bajty);
            WGranicach(format, [.. poczatki[i % poczatki.Length], .. bajty], TimeSpan.FromSeconds(10), 64L * Mb);
        }
    }

    private static string Powtorz(string s, int bajty) => new StringBuilder(bajty + s.Length).Insert(0, s, Math.Max(1, bajty / s.Length)).ToString();

    /// <summary>Wejścia graniczne w rozmiarze dopuszczanym przez API (wyciąg 5 MiB, wymiana 10 MiB, FA wg reguły): koszt ma rosnąć liniowo.</summary>
    public static TheoryData<string, string> Duze
    {
        get
        {
            var dane = new TheoryData<string, string>();
            foreach (var (format, wzorzec) in new[]
            {
                ("mt940", "opis"), ("mt940", "podpola"), ("mt940", "podpola_z_trescia"), ("mt940", "referencja"), ("mt940", "tagi"), ("mt940", "transakcje"),
                ("camt053", "zagniezdzenie"), ("camt053", "wpisy"), ("camt053", "atrybuty"), ("camt053", "szczegoly"),
                ("csv-wyciag", "cudzyslow"), ("csv-wyciag", "separatory"), ("csv-wyciag", "wiersze"),
                ("csv", "cudzyslow"), ("csv", "separatory"), ("csv", "wiersze"),
                ("json", "zagniezdzenie"), ("pole", "zagniezdzenie"), ("pole", "tablica"), ("json", "tablica"), ("json", "klucze"),
                ("fa3", "zagniezdzenie"), ("fa3", "wiersze"), ("fa3", "atrybuty"), ("fa3", "obce"),
                ("ocr", "cyfry"), ("ocr", "nip"), ("ocr", "linie"), ("ocr", "litery"),
                ("xlsx", "bomba"),
            })
            {
                dane.Add(format, wzorzec);
            }

            return dane;
        }
    }

    private static string Duzy(string format, string wzorzec, int n) => (format, wzorzec) switch
    {
        ("mt940", "opis") => Mt940.Replace("?21za uslugi", "\n" + Powtorz("dalszy opis\n", n), StringComparison.Ordinal),
        ("mt940", "podpola_z_trescia") => Mt940.Replace("?21za uslugi", Powtorz("?20abc", n), StringComparison.Ordinal),
        ("mt940", "podpola") => Mt940.Replace("?21za uslugi", Powtorz("?20", n), StringComparison.Ordinal),
        ("mt940", "referencja") => Mt940.Replace("//BANKREF1", new string('A', n), StringComparison.Ordinal),
        ("mt940", "tagi") => Mt940.Replace("/REMI/Wplata", Powtorz("/REMI/", n), StringComparison.Ordinal),
        ("mt940", "transakcje") => Mt940.Replace(":62F", Powtorz(":61:261203C1,00NTRFREF\n:86:x\n", n) + ":62F", StringComparison.Ordinal),
        ("camt053", "zagniezdzenie") => Powtorz("<a>", n),
        ("camt053", "wpisy") => Camt.Replace("</Stmt>", Powtorz("<Ntry><Amt Ccy=\"PLN\">1</Amt><CdtDbtInd>CRDT</CdtDbtInd><BookgDt><Dt>2026-12-02</Dt></BookgDt></Ntry>", n) + "</Stmt>", StringComparison.Ordinal),
        ("camt053", "szczegoly") => Camt.Replace("</NtryDtls>", Powtorz("<TxDtls><Amt Ccy=\"PLN\">1</Amt></TxDtls>", n) + "</NtryDtls>", StringComparison.Ordinal),
        ("camt053", "atrybuty") => Camt.Replace("<Stmt>", "<Stmt " + Atrybuty(n) + ">", StringComparison.Ordinal),
        ("csv-wyciag" or "csv", "cudzyslow") => Csv + new string('"', n),
        ("csv-wyciag" or "csv", "separatory") => Csv + new string(';', n),
        ("csv-wyciag" or "csv", "wiersze") => Csv + Powtorz("03.12.2026;250,00;Jan;;Wplata;1\n", n),
        ("json" or "pole", "zagniezdzenie") => new string('[', n),
        ("json" or "pole", "tablica") => "[" + Powtorz("{\"a\":1},", n) + "{\"a\":1}]",
        ("json", "klucze") => "[{" + string.Join(',', Enumerable.Range(0, n / 12).Select(i => $"\"k{i}\":1")) + "}]",
        ("fa3", "zagniezdzenie") => "<Faktura><Fa>" + Powtorz("<a>", n),
        ("fa3", "wiersze") => PodstawowaFa().Replace("</Fa>", Powtorz("<FaWiersz><NrWierszaFa>2</NrWierszaFa><P_7>x</P_7><P_11>1.00</P_11><P_12>23</P_12></FaWiersz>", n) + "</Fa>", StringComparison.Ordinal),
        ("fa3", "atrybuty") => PodstawowaFa().Replace("<Fa>", "<Fa " + Atrybuty(n) + ">", StringComparison.Ordinal),
        ("fa3", "obce") => PodstawowaFa().Replace("</Fa>", string.Concat(Enumerable.Range(0, n / 16).Select(i => $"<x{i}>1</x{i}>")) + "</Fa>", StringComparison.Ordinal),
        ("ocr", "cyfry") => new string('1', n),
        ("ocr", "nip") => Powtorz("NIP 12 34-", n),
        ("ocr", "litery") => Powtorz("PL12 ABCD ", n),
        ("ocr", "linie") => Powtorz("Sprzedawca NIP 5260250274 brutto 1 000,00\n", n),
        _ => throw new ArgumentOutOfRangeException(nameof(wzorzec), wzorzec, null),
    };

    private static string Atrybuty(int n) => string.Join(' ', Enumerable.Range(0, n / 12).Select(i => $"a{i}=\"1\""));

    private static string PodstawowaFa() => Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(Golden(), "podstawowa.xml")));

    [Theory]
    [MemberData(nameof(Duze))]
    public void Duze_wejscia_graniczne_mieszcza_sie_w_czasie_i_pamieci(string format, string wzorzec)
    {
        // Tekst OCR to najwyżej kilkadziesiąt stron, więc 200 KB; pozostałe w pobliżu limitów API.
        var rozmiar = format switch { "ocr" => 200_000, "fa3" => Fa.MaksRozmiarZZalacznikiem - 200_000, _ => 4 * Mb };
        var tresc = format == "xlsx" ? Bomba() : Utf8(Duzy(format, wzorzec, rozmiar));

        // Zwykle najwyżej sekunda; zapas na współdzieloną maszynę. Algorytm kwadratowy i tak go przekracza.
        WGranicach(format, tresc, TimeSpan.FromSeconds(60), 1024L * Mb);
    }

    /// <summary>Arkusz, który po rozpakowaniu ma 300 MB zer — limit rozmiaru musi przerwać odczyt.</summary>
    private static byte[] Bomba()
    {
        using var bufor = new MemoryStream();
        bufor.Write(Xlsx());
        using (var zip = new ZipArchive(bufor, ZipArchiveMode.Update, leaveOpen: true))
        {
            var stary = zip.Entries.First(e => e.FullName.Contains("sheet1", StringComparison.OrdinalIgnoreCase));
            var nazwa = stary.FullName;
            stary.Delete();
            using var s = zip.CreateEntry(nazwa, CompressionLevel.Fastest).Open();
            var zera = new byte[Mb];
            Array.Fill(zera, (byte)' ');
            s.Write("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"u8);
            for (var i = 0; i < 300; i++)
            {
                s.Write(zera);
            }
        }

        return bufor.ToArray();
    }

    [Fact]
    public void Kazdy_parser_wyciagow_ma_test_odpornosci()
    {
        var parsery = typeof(IStatementParser).Assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IStatementParser).IsAssignableFrom(t)).Select(t => t.Name);
        parsery.Order(StringComparer.Ordinal).ToList().ShouldBe([nameof(Camt053StatementParser), nameof(CsvStatementParser), nameof(Mt940StatementParser)], customMessage: "nowy parser dopisz do Formaty i Duze w tym teście");
    }

    [Theory]
    [InlineData("<!DOCTYPE a [<!ENTITY x \"xx\">]><a>&x;</a>")]
    [InlineData("<!DOCTYPE a SYSTEM \"http://127.0.0.1/a.dtd\"><a/>")]
    public void Bezpieczny_xml_odrzuca_dtd(string xml) => Should.Throw<XmlException>(() => BezpiecznyXml.Wczytaj(new StringReader(xml), 1000));
}
