using MojeKpir.Application.Ocr;
using MojeKpir.Application.Ocr.Extractors;

namespace MojeKpir.Application.UnitTests.Ocr;

/// <summary>Ekstrakcja danych z tekstu faktur (język polski), parsowanie kwot/dat oraz składanie i zatwierdzanie szkicu — dane syntetyczne.</summary>
public sealed class OcrExtractionTests
{
    private static LiniaOcr L(string tekst, decimal y, decimal x = 0.1m, int strona = 1) => new(tekst, new RegionOcr(strona, x, y, 0.3m, 0.012m), 1m);

    private static async Task<SzkicDokumentu> SzkicAsync(params LiniaOcr[] linie)
    {
        var wynik = await new ReguliPlExtractor().WyodrebnijAsync(new TekstDokumentu(linie, "test", 1), CancellationToken.None);
        return SzkicLogika.Zloz([wynik]);
    }

    private static LiniaOcr[] Faktura() =>
    [
        L("Faktura VAT nr FV/12/2026", 0.05m),
        L("Data wystawienia: 01.12.2026", 0.08m),
        L("Sprzedawca", 0.15m, 0.1m),
        L("Nabywca", 0.15m, 0.6m),
        L("ACME Sp. z o.o.", 0.17m, 0.1m),
        L("Klient Testowy S.A.", 0.17m, 0.6m),
        L("NIP: 526-025-02-74", 0.19m, 0.1m),
        L("NIP: 774-000-14-54", 0.19m, 0.6m),
        L("Razem   1 000,00   230,00   1 230,00", 0.5m),
        L("Do zapłaty: 1 230,00 zł", 0.55m),
        L("Konto: PL61 1090 1014 0000 0712 1981 2874", 0.6m),
    ];

    [Fact]
    public async Task Wyciaga_wszystkie_pola_z_polskiej_faktury_z_diakrytykami()
    {
        var szkic = await SzkicAsync(Faktura());

        szkic.Wartosc(PolaSzkicu.NumerFaktury).ShouldBe("FV/12/2026");
        szkic.Wartosc(PolaSzkicu.DataWystawienia).ShouldBe("2026-12-01");
        szkic.Wartosc(PolaSzkicu.SprzedawcaNazwa).ShouldBe("ACME Sp. z o.o.");
        szkic.Wartosc(PolaSzkicu.NabywcaNazwa).ShouldBe("Klient Testowy S.A.");
        szkic.Wartosc(PolaSzkicu.SprzedawcaNip).ShouldBe("5260250274");
        szkic.Wartosc(PolaSzkicu.NabywcaNip).ShouldBe("7740001454");
        szkic.Wartosc(PolaSzkicu.Netto).ShouldBe("1000.00");
        szkic.Wartosc(PolaSzkicu.Vat).ShouldBe("230.00");
        szkic.Wartosc(PolaSzkicu.Brutto).ShouldBe("1230.00");
        szkic.Wartosc(PolaSzkicu.Waluta).ShouldBe("PLN");
        szkic.Wartosc(PolaSzkicu.Iban).ShouldBe("PL61109010140000071219812874");
        szkic.Ostrzezenia.ShouldBeEmpty();
    }

    [Fact]
    public async Task Pewnosc_i_zrodlo_sa_podawane_dla_kazdego_pola()
    {
        var szkic = await SzkicAsync(Faktura());

        foreach (var (_, pole) in szkic.Pola)
        {
            pole.Pewnosc.ShouldBeInRange(0m, 1m);
            pole.Zrodlo.ShouldNotBeNull();
            pole.Fragment.ShouldNotBeNullOrWhiteSpace();
            pole.Ekstraktor.ShouldBe("reguly-pl");
        }

        // Spójne kwoty (netto + VAT = brutto) podnoszą pewność; NIP z poprawną sumą ma wysoką pewność.
        szkic.Pola[PolaSzkicu.Brutto].Pewnosc.ShouldBeGreaterThanOrEqualTo(0.95m);
        szkic.Pola[PolaSzkicu.SprzedawcaNip].Pewnosc.ShouldBeGreaterThanOrEqualTo(0.9m);
        szkic.Pola[PolaSzkicu.NumerFaktury].Zrodlo!.Y.ShouldBe(0.05m);
    }

    [Fact]
    public async Task Niespojne_kwoty_obnizaja_pewnosc_i_daja_ostrzezenie()
    {
        var linie = Faktura().Select(l => l.Tekst.StartsWith("Razem", StringComparison.Ordinal) ? L("Razem   1 000,00   230,00   1 300,00", 0.5m) : l).ToArray();
        var szkic = await SzkicAsync(linie);

        szkic.Ostrzezenia.ShouldContain("ocr.suma_niezgodna");
        szkic.Pola[PolaSzkicu.Brutto].Pewnosc.ShouldBeLessThanOrEqualTo(0.4m);
    }

    [Fact]
    public async Task Niepoprawny_nip_zostaje_z_niska_pewnoscia()
    {
        var linie = Faktura().Select(l => l.Tekst.StartsWith("NIP: 526", StringComparison.Ordinal) ? L("NIP: 526-025-02-75", 0.19m, 0.1m) : l).ToArray();
        var szkic = await SzkicAsync(linie);

        szkic.Pola[PolaSzkicu.SprzedawcaNip].Wartosc.ShouldBe("5260250275");
        szkic.Pola[PolaSzkicu.SprzedawcaNip].Pewnosc.ShouldBeLessThanOrEqualTo(0.2m);
    }

    [Fact]
    public async Task Brak_pol_nie_jest_zgadywany_i_daje_ostrzezenia()
    {
        var szkic = await SzkicAsync(L("Jakis tekst bez danych faktury", 0.1m), L("Strona 1 z 1", 0.9m));

        szkic.Pola.ShouldBeEmpty();
        szkic.Ostrzezenia.ShouldContain("ocr.brak_pola:numerFaktury");
        szkic.Ostrzezenia.ShouldContain("ocr.brak_pola:brutto");
        szkic.Ostrzezenia.ShouldContain("ocr.brak_pola:sprzedawcaNip");
    }

    [Fact]
    public async Task Kwoty_w_naglowku_tabeli_i_nastepnym_wierszu_sa_mapowane_po_kolei()
    {
        var szkic = await SzkicAsync(L("Wartość netto   VAT   Wartość brutto", 0.4m), L("100,00   23,00   123,00", 0.43m));

        szkic.Wartosc(PolaSzkicu.Netto).ShouldBe("100.00");
        szkic.Wartosc(PolaSzkicu.Vat).ShouldBe("23.00");
        szkic.Wartosc(PolaSzkicu.Brutto).ShouldBe("123.00");
    }

    [Fact]
    public async Task Faktura_vat_w_tytule_nie_jest_kwota_vat_a_stawka_procentowa_nie_jest_kwota()
    {
        var szkic = await SzkicAsync(L("Faktura VAT nr 7/2026", 0.05m), L("Stawka VAT 23%", 0.3m), L("Brutto: 246,00 EUR", 0.5m));

        szkic.Pola.ContainsKey(PolaSzkicu.Vat).ShouldBeFalse();
        szkic.Wartosc(PolaSzkicu.Brutto).ShouldBe("246.00");
        szkic.Wartosc(PolaSzkicu.Waluta).ShouldBe("EUR");
        szkic.Wartosc(PolaSzkicu.NumerFaktury).ShouldBe("7/2026");
    }

    [Fact]
    public async Task Iban_o_blednej_sumie_kontrolnej_jest_odrzucany()
    {
        var szkic = await SzkicAsync(L("Nr rachunku: PL61 1090 1014 0000 0712 1981 2875", 0.6m));

        szkic.Pola.ContainsKey(PolaSzkicu.Iban).ShouldBeFalse();
    }

    [Fact]
    public async Task Tekst_wrogi_nie_zawiesza_ekstraktora()
    {
        var wrogi = new string('9', 5000) + " NIP " + new string(' ', 5000) + string.Concat(Enumerable.Repeat("1.", 3000));
        var t = System.Diagnostics.Stopwatch.StartNew();
        await SzkicAsync(L(wrogi, 0.1m), L(new string('(', 4000), 0.2m));

        t.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData("1 234,56", "1234.56")]
    [InlineData("1.234,56", "1234.56")]
    [InlineData("1234.56", "1234.56")]
    [InlineData("1 234,56", "1234.56")]
    [InlineData("0,99", "0.99")]
    public void Parsowanie_kwot_polskich_i_angielskich(string wejscie, string oczekiwane) =>
        Parsowanie.FormatujKwote(Parsowanie.ParsujKwote(wejscie)!.Value).ShouldBe(oczekiwane);

    [Theory]
    [InlineData("1230.00", true)]
    [InlineData("12", true)]
    [InlineData("1230.001", false)]
    [InlineData("1 230,00", false)]
    [InlineData("-5.00", false)]
    [InlineData("abc", false)]
    [InlineData("", false)]
    public void Kwota_wpisana_przez_uzytkownika_wymaga_kropki_i_max_2_miejsc(string wejscie, bool ok) => Parsowanie.KwotaPoprawna(wejscie, out _).ShouldBe(ok);

    [Fact]
    public void Zatwierdz_zachowuje_zrodlo_niezmienionych_pol_i_oznacza_reczne()
    {
        var zapisany = SzkicLogika.Zloz([new Dictionary<string, PoleSzkicu>
        {
            [PolaSzkicu.Brutto] = new("1230.00", 0.9m, new RegionOcr(1, 0.1m, 0.2m, 0.1m, 0.01m), "Do zapłaty", "reguly-pl"),
            [PolaSzkicu.Netto] = new("1000.00", 0.8m, null, null, "reguly-pl"),
        }]);

        var wynik = SzkicLogika.Zatwierdz(zapisany, new Dictionary<string, string?>
        {
            [PolaSzkicu.Brutto] = "1230.00",
            [PolaSzkicu.Netto] = "1100.00",
            [PolaSzkicu.NumerFaktury] = "FV/1/2026",
            [PolaSzkicu.Iban] = null,
        });

        wynik.IsSuccess.ShouldBeTrue(wynik.IsFailure ? wynik.Error.Message : string.Empty);
        wynik.Value.Pola[PolaSzkicu.Brutto].Pewnosc.ShouldBe(0.9m);
        wynik.Value.Pola[PolaSzkicu.Brutto].Zrodlo.ShouldNotBeNull();
        wynik.Value.Pola[PolaSzkicu.Netto].Ekstraktor.ShouldBe("reczne");
        wynik.Value.Pola[PolaSzkicu.Netto].Pewnosc.ShouldBe(1m);
        wynik.Value.Pola.ContainsKey(PolaSzkicu.Iban).ShouldBeFalse();
    }

    [Theory]
    [InlineData(PolaSzkicu.SprzedawcaNip, "5260250275")]
    [InlineData(PolaSzkicu.Iban, "PL00")]
    [InlineData(PolaSzkicu.Brutto, "12,5")]
    [InlineData(PolaSzkicu.DataWystawienia, "2026-13-40")]
    [InlineData(PolaSzkicu.Waluta, "pln1")]
    [InlineData("nieznanePole", "x")]
    public void Zatwierdz_odrzuca_niepoprawne_wartosci_ze_wskazaniem_pola(string pole, string wartosc)
    {
        var wynik = SzkicLogika.Zatwierdz(SzkicDokumentu.Pusty, new Dictionary<string, string?> { [pole] = wartosc });

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Details.ShouldNotBeNull();
        wynik.Error.Details!.ContainsKey(pole).ShouldBeTrue();
    }

    [Fact]
    public void Zatwierdz_wymaga_zgodnosci_netto_vat_brutto()
    {
        var wynik = SzkicLogika.Zatwierdz(SzkicDokumentu.Pusty, new Dictionary<string, string?>
        {
            [PolaSzkicu.Netto] = "100.00", [PolaSzkicu.Vat] = "23.00", [PolaSzkicu.Brutto] = "124.00",
        });

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Details!.ContainsKey(PolaSzkicu.Brutto).ShouldBeTrue();
    }

    [Fact]
    public void Zloz_odrzuca_wartosci_z_obcego_ekstraktora_ktore_nie_przechodza_walidacji()
    {
        var szkic = SzkicLogika.Zloz([new Dictionary<string, PoleSzkicu>
        {
            [PolaSzkicu.Brutto] = new("abc", 0.99m, null, null, "plugin"),
            [PolaSzkicu.SprzedawcaNip] = new("123", 0.99m, null, null, "plugin"),
            ["zly klucz!"] = new("x", 0.5m, null, null, "plugin"),
            ["numerZamowienia"] = new("ZAM-1", 1.7m, null, null, "plugin"),
            [PolaSzkicu.Iban] = new("PL61109010140000071219812874\u0007", 0.5m, null, null, "plugin"),
        }]);

        szkic.Pola.Keys.ShouldBe(["numerZamowienia"]);
        szkic.Pola["numerZamowienia"].Pewnosc.ShouldBe(1m);
        szkic.Ostrzezenia.ShouldContain("ocr.pole_niepoprawne:brutto");
        szkic.Ostrzezenia.ShouldContain("ocr.pole_niepoprawne:iban");
    }

    [Fact]
    public void Wiersze_scalaja_segmenty_o_tym_samym_polozeniu_pionowym()
    {
        var tekst = new TekstDokumentu([L("Lewa", 0.2m, 0.1m), L("Prawa", 0.2m, 0.6m), L("Nizej", 0.3m, 0.1m)], "t", 1);

        tekst.Wiersze.Select(w => w.Tekst).ShouldBe(["Lewa   Prawa", "Nizej"]);
    }

    [Fact]
    public void Rejestry_odrzucaja_zduplikowane_kody()
    {
        Should.Throw<InvalidOperationException>(() => new RejestrEkstraktorowOcr([new ReguliPlExtractor(), new ReguliPlExtractor()]));
    }
}
