using Microsoft.Extensions.Options;
using MojeKpir.Application.Ocr;
using MojeKpir.Application.Ocr.Extractors;
using MojeKpir.Infrastructure.Ocr;
using MojeKpir.Testing;

namespace MojeKpir.Infrastructure.IntegrationTests.Ocr;

/// <summary>Silniki odczytu tekstu na syntetycznych plikach generowanych w kodzie (bez zewnętrznych binarek; test Tesseracta pomijany, gdy go brak).</summary>
public sealed class OcrSilnikiTests
{
    private static readonly byte[] NieObraz = [1, 2, 3];

    private static WejscieOcr Wejscie(byte[] bajty, string typ, int maksStron = 5) => new(bajty, typ, maksStron, "pol");

    [Fact]
    public async Task Pdf_z_warstwa_tekstowa_daje_linie_z_pozycjami_i_kolumnami()
    {
        var pdf = SyntheticDocuments.Pdf(SyntheticDocuments.InvoiceLines());
        var tekst = await new PdfTextLayerOcrEngine().RozpoznajAsync(Wejscie(pdf, "application/pdf"), TestContext.Current.CancellationToken);

        tekst.Silnik.ShouldBe("pdf-tekst");
        tekst.LiczbaStron.ShouldBe(1);
        tekst.Linie.ShouldContain(l => l.Tekst == "Faktura VAT nr FV/12/2026");
        // Duży odstęp poziomy dzieli wiersz na osobne segmenty (kolumny sprzedawca | nabywca).
        var sprzedawca = tekst.Linie.Single(l => l.Tekst == "Sprzedawca");
        var nabywca = tekst.Linie.Single(l => l.Tekst == "Nabywca");
        nabywca.Region.X.ShouldBeGreaterThan(sprzedawca.Region.X + 0.2m);
        Math.Abs(nabywca.Region.Y - sprzedawca.Region.Y).ShouldBeLessThan(0.01m);
        sprzedawca.Region.Strona.ShouldBe(1);
        // Układ z góry na dół: tytuł nad sprzedawcą.
        tekst.Linie.Single(l => l.Tekst.StartsWith("Faktura", StringComparison.Ordinal)).Region.Y.ShouldBeLessThan(sprzedawca.Region.Y);
    }

    [Fact]
    public async Task Pdf_bez_warstwy_tekstowej_zglasza_kod_bledu()
    {
        var ex = await Should.ThrowAsync<OcrException>(() =>
            new PdfTextLayerOcrEngine().RozpoznajAsync(Wejscie(SyntheticDocuments.PdfWithoutText(), "application/pdf"), TestContext.Current.CancellationToken));
        ex.Kod.ShouldBe("ocr.brak_warstwy_tekstowej");
    }

    [Theory]
    [InlineData("%PDF-1.4\nto nie jest pdf")]
    [InlineData("")]
    public async Task Uszkodzony_pdf_zglasza_kod_bez_wyjatku_parsera(string tresc)
    {
        var ex = await Should.ThrowAsync<OcrException>(() =>
            new PdfTextLayerOcrEngine().RozpoznajAsync(Wejscie(System.Text.Encoding.ASCII.GetBytes(tresc), "application/pdf"), TestContext.Current.CancellationToken));
        ex.Kod.ShouldBe("ocr.pdf_nieczytelny");
    }

    [Fact]
    public async Task Pdf_przekraczajacy_limit_stron_jest_odrzucony()
    {
        var pdf = SyntheticDocuments.Pdf(SyntheticDocuments.InvoiceLines());
        var ex = await Should.ThrowAsync<OcrException>(() => new PdfTextLayerOcrEngine().RozpoznajAsync(Wejscie(pdf, "application/pdf", maksStron: 0), TestContext.Current.CancellationToken));
        ex.Kod.ShouldBe("ocr.za_duzo_stron");
    }

    [Fact]
    public async Task Pipeline_pdf_do_szkicu_wyciaga_dane_faktury()
    {
        var pdf = SyntheticDocuments.Pdf(SyntheticDocuments.InvoiceLines());
        var tekst = await new PdfTextLayerOcrEngine().RozpoznajAsync(Wejscie(pdf, "application/pdf"), TestContext.Current.CancellationToken);
        var wynik = await new ReguliPlExtractor().WyodrebnijAsync(tekst, TestContext.Current.CancellationToken);
        var szkic = SzkicLogika.Zloz([wynik]);

        szkic.Wartosc(PolaSzkicu.NumerFaktury).ShouldBe("FV/12/2026");
        szkic.Wartosc(PolaSzkicu.DataWystawienia).ShouldBe("2026-12-01");
        szkic.Wartosc(PolaSzkicu.SprzedawcaNip).ShouldBe("5260250274");
        szkic.Wartosc(PolaSzkicu.NabywcaNip).ShouldBe("7740001454");
        szkic.Wartosc(PolaSzkicu.SprzedawcaNazwa).ShouldBe("ACME Sp. z o.o.");
        szkic.Wartosc(PolaSzkicu.NabywcaNazwa).ShouldBe("Klient Testowy S.A.");
        szkic.Wartosc(PolaSzkicu.Netto).ShouldBe("1000.00");
        szkic.Wartosc(PolaSzkicu.Vat).ShouldBe("230.00");
        szkic.Wartosc(PolaSzkicu.Brutto).ShouldBe("1230.00");
        szkic.Wartosc(PolaSzkicu.Waluta).ShouldBe("PLN");
        szkic.Wartosc(PolaSzkicu.Iban).ShouldBe("PL61109010140000071219812874");
        szkic.Pola[PolaSzkicu.Brutto].Zrodlo.ShouldNotBeNull();
        szkic.Ostrzezenia.ShouldBeEmpty();
    }

    // ---------- Tesseract (CLI): parser TSV zawsze, binarka tylko gdy jest ----------

    [Fact]
    public void Tesseract_parser_tsv_grupuje_slowa_w_linie_i_normalizuje_pozycje()
    {
        const string tsv = "level\tpage_num\tblock_num\tpar_num\tline_num\tword_num\tleft\ttop\twidth\theight\tconf\ttext\n"
            + "1\t1\t0\t0\t0\t0\t0\t0\t1000\t500\t-1\t\n"
            + "5\t1\t1\t1\t1\t1\t100\t50\t200\t40\t96.5\tFAKTURA\n"
            + "5\t1\t1\t1\t1\t2\t320\t50\t100\t40\t90\t123\n"
            + "5\t1\t1\t1\t2\t1\t100\t150\t100\t40\t80\tNIP\n";
        var linie = TesseractCliOcrEngine.ParsujTsv(tsv);

        linie.Count.ShouldBe(2);
        linie[0].Tekst.ShouldBe("FAKTURA 123");
        linie[0].Region.X.ShouldBe(0.1m);
        linie[0].Region.Y.ShouldBe(0.1m);
        linie[0].Region.Szerokosc.ShouldBe(0.32m);
        linie[0].Pewnosc.ShouldBe(0.9325m, 0.001m);
        linie[1].Tekst.ShouldBe("NIP");
    }

    [Theory]
    [InlineData("pol", true)]
    [InlineData("pol+eng", true)]
    [InlineData("pol_frak", true)]
    [InlineData("pol; rm -rf /", false)]
    [InlineData("../pol", false)]
    [InlineData("-c tessedit_write_images=1", false)]
    [InlineData("", false)]
    public void Tesseract_kod_jezyka_jest_whitelista(string jezyk, bool ok) => TesseractCliOcrEngine.JezykRegex().IsMatch(jezyk).ShouldBe(ok);

    [Fact]
    public void Tesseract_bez_sciezki_jest_niedostepny()
    {
        var silnik = new TesseractCliOcrEngine(Options.Create(new OcrOptions()));
        silnik.Dostepny.ShouldBeFalse();
        silnik.Obsluguje("image/png").ShouldBeTrue();
        silnik.Obsluguje("application/pdf").ShouldBeFalse();
    }

    [Fact]
    public async Task Tesseract_odrzuca_obraz_o_niepoprawnych_wymiarach_i_zly_jezyk()
    {
        var binarka = ZnajdzTesseract();
        if (binarka is null)
        {
            Assert.Skip("Brak binarki tesseract — test bramki wejściowej wymaga skonfigurowanej ścieżki (zob. docs/OCR.md).");
        }

        var silnik = new TesseractCliOcrEngine(Options.Create(new OcrOptions { Tesseract = { Path = binarka } }));
        (await Should.ThrowAsync<OcrException>(() => silnik.RozpoznajAsync(new WejscieOcr(NieObraz, "image/png", 1, "pol"), TestContext.Current.CancellationToken)))
            .Kod.ShouldBe("ocr.obraz_nieprawidlowy");
        (await Should.ThrowAsync<OcrException>(() => silnik.RozpoznajAsync(new WejscieOcr(SyntheticDocuments.BlankPng(), "image/png", 1, "pol; id"), TestContext.Current.CancellationToken)))
            .Kod.ShouldBe("ocr.konfiguracja_jezyka");
    }

    [Fact]
    public async Task Tesseract_rozpoznaje_wygenerowany_obraz()
    {
        var binarka = ZnajdzTesseract();
        if (binarka is null)
        {
            Assert.Skip("Brak binarki tesseract (apt install tesseract-ocr tesseract-ocr-pol) — test pomijany.");
        }

        var silnik = new TesseractCliOcrEngine(Options.Create(new OcrOptions { Tesseract = { Path = binarka } }));
        silnik.Dostepny.ShouldBeTrue();
        var png = SyntheticDocuments.PngWithText("FAKTURA 123");
        var tekst = await silnik.RozpoznajAsync(new WejscieOcr(png, "image/png", 1, "eng"), TestContext.Current.CancellationToken);

        tekst.Silnik.ShouldBe("tesseract");
        tekst.Linie.ShouldNotBeEmpty();
        tekst.Pelny.Any(char.IsLetterOrDigit).ShouldBeTrue();
        tekst.Linie.ShouldAllBe(l => l.Region.X >= 0 && l.Region.X <= 1 && l.Region.Y >= 0 && l.Region.Y <= 1);
    }

    private static readonly string[] MozliweSciezki = ["/usr/bin/tesseract", "/usr/local/bin/tesseract", "/opt/homebrew/bin/tesseract"];

    private static string? ZnajdzTesseract() => MozliweSciezki.FirstOrDefault(File.Exists);
}
