using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Ksef;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Jpk;
using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Application.UnitTests.Ksef;

/// <summary>
/// Etap 06a: zapis faktury w strukturze FA(3) na regule <c>ksef.fa</c> z plików danych — golden files (<c>UPDATE_SNAPSHOTS=1</c> odświeża), walidacja oficjalnym
/// schematem XSD i odczyt własnych plików z powrotem.
/// </summary>
public sealed class StrukturaFaTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzien = new(2026, 12, 20);
    private static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private static readonly RegulaFa Regula = Dane<RegulaFa>("ksef.fa");
    private static readonly ZasadyFakturyVat Zasady = new(2, "OdSumyStawki", ["OdSumyStawki", "SumaPozycji"], ["zw"], 15000m, 15, 60)
    {
        TransakcjeZagraniczne = Dane<List<TransakcjaZagraniczna>>("vat.transakcje_zagraniczne"),
    };

    private static readonly StronaFaktury Sprzedawca = new("Zażółć Gęślą Jaźń", "5260250274", "PL", "Prosta 1", "00-001 Warszawa");
    private static readonly StronaFaktury Klient = new("Klient & Syn SA", "1234563218", "PL", "Krzywa 2", "30-001 Kraków");
    private static readonly StronaFaktury Niemiec = new("Kunde GmbH", "DE123456789", "DE", "Hauptstr. 1", "10115 Berlin");
    private static readonly StronaFaktury Konsument = new("Jan Kowalski", null, "PL", "Polna 3", null);
    private static readonly RachunekFa Rachunek = new("PL61109010140000071219812874", "Bank Testowy");

    private static readonly ServiceProvider Uslugi = Zbuduj();

    private static ServiceProvider Zbuduj()
    {
        var s = new ServiceCollection();
        new KsefModule().AddServices(s, new ConfigurationBuilder().Build());
        s.AddJpkInfrastructure();
        return s.BuildServiceProvider();
    }

    private static T Dane<T>(string klucz) => RuleDataSeeder.EmbeddedFiles([typeof(RuleDataSeeder).Assembly])
        .SelectMany(f => JsonDocument.Parse(f.Json).RootElement.EnumerateArray()).Last(r => r.GetProperty("klucz").GetString() == klucz)
        .GetProperty("wartosc").Deserialize<T>(Opcje)!;

    private static DaneFaktury Faktura(StronaFaktury nabywca, params DanePozycjiFaktury[] pozycje) =>
        new(Dzien, new DateOnly(2026, 12, 18), Sprzedawca, nabywca, null, MetodaLiczeniaFaktury.OdNetto, MetodaSumowaniaVat.OdSumyStawki, pozycje, TerminPlatnosci: new DateOnly(2027, 1, 3));

    private static Faktura Szkic(DaneFaktury dane, RodzajFaktury rodzaj = RodzajFaktury.Podstawowa)
    {
        var f = Domain.Dokumenty.Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "FV", dane, Zasady, Teraz, rodzaj);
        f.IsSuccess.ShouldBeTrue(f.IsFailure ? JsonSerializer.Serialize(f.Error) : null);
        return f.Value;
    }

    private static Faktura Wystaw(Faktura f, string numer)
    {
        var w = f.Wystaw(numer, Zasady, Teraz);
        w.IsSuccess.ShouldBeTrue(w.IsFailure ? JsonSerializer.Serialize(w.Error) : null);
        return f;
    }

    private static Faktura Korekta(Faktura pierwotna, DaneFaktury dane, string numer)
    {
        var k = Domain.Dokumenty.Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", pierwotna, null, Dzien, Teraz).Value;
        var zmiana = k.Zmien(dane, Zasady);
        zmiana.IsSuccess.ShouldBeTrue(zmiana.IsFailure ? JsonSerializer.Serialize(zmiana.Error) : null);
        return Wystaw(k, numer);
    }

    private static List<ProblemKsef> Problemy(KontekstFa k) => [.. Uslugi.GetServices<ISprawdzenieFa>().SelectMany(s => s.Sprawdz(k))];

    /// <summary>Zapisuje plik, porównuje ze wzorcem, sprawdza wymogi KSeF i schemat, a potem odczytuje z powrotem.</summary>
    private static FakturaZKsef Sprawdz(string nazwa, KontekstFa k)
    {
        Problemy(k).ShouldNotContain(p => p.Blokuje);
        var plik = Uslugi.GetRequiredService<ZapisFa>().Zapisz(k);
        Uslugi.GetRequiredService<ZapisFa>().Zapisz(k).ShouldBe(plik);
        var (dokument, bledy) = Uslugi.GetRequiredService<SprawdzaniePlikuFa>().Sprawdz(plik, Regula);
        bledy.ShouldBeEmpty();
        Porownaj(nazwa, Encoding.UTF8.GetString(plik));

        var odczyt = OdczytFa.Odczytaj(dokument!, Regula);
        odczyt.Numer.ShouldBe(k.Faktura.Numer);
        odczyt.DataWystawienia.ShouldBe(k.Faktura.DataWystawienia);
        odczyt.BruttoRazem.ShouldBe(k.Faktura.BruttoRazem);
        odczyt.Sumy.Select(s => (s.Stawka, s.Netto, s.Vat)).ShouldBe(k.Faktura.Podsumowanie.Select(s => ((string?)s.StawkaVat, s.Netto, s.Vat)), ignoreOrder: true);
        odczyt.UwagiOdczytu.ShouldNotContain(u => u.Kod == "suma_rozbiezna" || u.Kod == "brak_pola" || u.Kod == "nieznana_stawka");
        return odczyt;
    }

    private static KontekstFa Kontekst(Faktura f, bool kasowa = false, RachunekFa? rachunek = null, string? przyczyna = null) => new(f, Regula, Dzien, kasowa, rachunek, przyczyna);

    [Fact]
    public void Podstawowa_ze_zwolnieniem_mpp_i_znakami_zakazanymi()
    {
        var f = Wystaw(Szkic(Faktura(
            Klient, new("Usługa  „żółta”\u0007 <A&B>", "szt.", 2m, 617.28m, "23", "62.01.11.0"), new("Książka", "szt.", 1.5m, 10m, "5"), new("Szkolenie", null, 1m, 200m, "zw")) with
        {
            MechanizmPodzielonejPlatnosci = true, PodstawaZwolnieniaKod = "art43ust1", PodstawaZwolnienia = "art. 43 ust. 1 pkt 26 ustawy o VAT", Uwagi = "Dziękujemy\nza współpracę\uFFFE",
        }), "FV/1/2026");
        var o = Sprawdz("podstawowa.xml", Kontekst(f, kasowa: true, Rachunek));
        o.MechanizmPodzielonejPlatnosci.ShouldBeTrue();
        o.MetodaKasowa.ShouldBeTrue();
        o.Rachunek.ShouldBe(Rachunek.Numer);
        o.Nabywca.ShouldBe(Klient);
        o.UwagiOdczytu.Where(u => u.Kod != "nieprzeniesione").ShouldBeEmpty();

        var zakup = o.DoZakupu("materialy", "5260250274-20261220-0123456789AB-CD", Dzien).Value;
        zakup.Pozycje!.Select(p => (p.Opis, p.Netto, p.Vat, p.StawkaVat)).ShouldBe(
            [("Usługa „żółta” <A&B>", 1234.56m, 283.95m, "23"), ("Książka", 15m, 0.75m, "5"), ("Szkolenie", 200m, 0m, "zw")], ignoreOrder: true);
        zakup.Dostawca!.Nip.ShouldBe("5260250274");
    }

    [Fact]
    public void Od_brutto_dla_konsumenta()
    {
        var f = Wystaw(Szkic(Faktura(Konsument, new("Kubek", "szt.", 3m, 33.33m, "23"), new("Kubek mały", "szt.", 1m, 19.99m, "23")) with { MetodaLiczenia = MetodaLiczeniaFaktury.OdBrutto }), "FV/2/2026");
        var o = Sprawdz("od-brutto.xml", Kontekst(f));
        Problemy(Kontekst(f)).Select(p => p.Kod).ShouldBe(["nabywca_poza_ksef"]);

        // Podatek liczony od sumy stawki: różnica groszowa trafia do największej pozycji.
        var zakup = o.DoZakupu(null, null, null).Value;
        zakup.Pozycje!.Count.ShouldBe(2);
        (zakup.Pozycje!.Sum(p => p.Netto), zakup.Pozycje!.Sum(p => p.Vat)).ShouldBe((f.NettoRazem, f.VatRazem));
    }

    [Theory]
    [InlineData("wdt")]
    [InlineData("np-ue")]
    public void Zagraniczna_w_walucie(string stawka)
    {
        var f = Wystaw(Szkic(Faktura(Niemiec, new DanePozycjiFaktury("Entwicklung", "h", 10m, 100.5m, stawka)) with
        {
            Waluta = "EUR", Kurs = new KursFaktury(4.2512m, new DateOnly(2026, 12, 17), "245/A/NBP/2026", "Nbp", null),
        }), "FV/3/2026");
        var o = Sprawdz($"zagraniczna-{stawka}.xml", Kontekst(f, rachunek: Rachunek));
        o.Waluta.ShouldBe("EUR");
        o.Nabywca!.Nip.ShouldBe("DE123456789");
        o.OdwrotneObciazenie.ShouldBe(stawka == "np-ue");
    }

    [Fact]
    public void Krajowa_w_walucie_ma_podatek_w_zlotych()
    {
        var f = Wystaw(Szkic(Faktura(Klient, new DanePozycjiFaktury("Usługa", "h", 1m, 100m, "23")) with
        {
            Waluta = "EUR", Kurs = new KursFaktury(4.2512m, new DateOnly(2026, 12, 17), "245/A/NBP/2026", "Nbp", null),
        }), "FV/4/2026");
        Sprawdz("waluta-krajowa.xml", Kontekst(f));
        XDocument.Parse(Encoding.UTF8.GetString(Uslugi.GetRequiredService<ZapisFa>().Zapisz(Kontekst(f)))).Descendants().Single(e => e.Name.LocalName == "P_14_1W").Value.ShouldBe("97.78");
    }

    [Fact]
    public void Korekta_pokazuje_tylko_zmienione_wiersze_i_zmiane_adresu()
    {
        var dane = Faktura(Klient, new("Usługa", "szt.", 2m, 617.28m, "23"), new("Bez zmian", "szt.", 1m, 50m, "8"));
        var pierwotna = Wystaw(Szkic(dane), "FV/1/2026");
        var poprawiony = Klient with { AdresL1 = "Prosta 5" };
        var k = Korekta(pierwotna, dane with
        {
            Nabywca = poprawiony, Pozycje = [new("Usługa", "szt.", 2m, 500m, "23"), new("Bez zmian", "szt.", 1m, 50m, "8")],
            PrzyczynaKorekty = new PrzyczynaKorekty("opust", CharakterPrzyczynyKorekty.Nastepcza, null),
        }, "KOR/1/2026");
        var o = Sprawdz("korekta.xml", Kontekst(k, przyczyna: "Opust lub obniżka ceny"));
        o.CzyKorekta.ShouldBeTrue();
        o.Wiersze.Select(w => (w.Nazwa, w.StanPrzed, w.CenaJednostkowa)).ShouldBe([("Usługa", true, 617.28m), ("Usługa", false, 500m)]);
        o.Korygowane.Single().ShouldBe(new KorygowanaZKsef("FV/1/2026", Dzien, null));
        o.Nabywca!.AdresL1.ShouldBe("Prosta 5");

        // Korekta zakupu: pozycje to różnice ze znakiem, po jednej na stawkę.
        var zakup = o.DoZakupu(null, null, null).Value;
        zakup.Pozycje!.Select(p => (p.Netto, p.Vat, p.StawkaVat)).ShouldBe([(-234.56m, -53.95m, "23")]);
        zakup.Korekta!.KorygowanyNumer.ShouldBe("FV/1/2026");
    }

    [Fact]
    public void Zmiana_powiazania_z_katalogiem_nie_tworzy_wierszy_korekty()
    {
        DaneFaktury Dane(Guid? katalog, decimal cena) => Faktura(
            Klient, new("Usługa", "szt.", 1m, cena, "23"), new("Bez zmian", "szt.", 1m, 50m, "8", PozycjaKataloguId: katalog));
        var pierwotna = Wystaw(Szkic(Dane(Guid.CreateVersion7(), 100m)), "FV/1/2026");
        var k = Korekta(pierwotna, Dane(null, 90m) with { PrzyczynaKorekty = new PrzyczynaKorekty("opust", CharakterPrzyczynyKorekty.Nastepcza, null) }, "KOR/1/2026");
        var plik = Encoding.UTF8.GetString(Uslugi.GetRequiredService<ZapisFa>().Zapisz(Kontekst(k)));
        plik.ShouldContain("Usługa");
        plik.ShouldNotContain("Bez zmian");
        plik.ShouldNotContain("katalog", Case.Insensitive);
    }

    [Fact]
    public void Zmiana_numeru_nabywcy_wymaga_korekty_do_zera()
    {
        var dane = Faktura(Klient, new DanePozycjiFaktury("Usługa", "szt.", 1m, 100m, "23"));
        var k = Korekta(Wystaw(Szkic(dane), "FV/1/2026"), dane with
        {
            Nabywca = Klient with { Nip = "5252248481" }, PrzyczynaKorekty = new PrzyczynaKorekty("pomylka", CharakterPrzyczynyKorekty.Pierwotna, "NIP"),
        }, "KOR/1/2026");
        Problemy(Kontekst(k)).ShouldContain(p => p.Kod == "korekta_numeru_nabywcy" && p.Blokuje);
    }

    [Fact]
    public void Zaliczka_i_faktura_koncowa()
    {
        var zamowienie = Faktura(Klient, new("Sklep internetowy", "szt.", 1m, 1000m, "23"), new("Wdrożenie", "h", 10m, 50m, "8")) with { KwotaZaliczki = 885m };
        var zaliczka = Wystaw(Szkic(zamowienie, RodzajFaktury.Zaliczkowa), "FZAL/1/2026");
        Sprawdz("zaliczkowa.xml", Kontekst(zaliczka, rachunek: Rachunek)).Rodzaj.ShouldBe("ZAL");

        var koncowa = Domain.Dokumenty.Faktura.UtworzKolejnyWZamowieniu(
            new FakturaId(Guid.CreateVersion7()), "FKON", RodzajFaktury.Koncowa, zaliczka, [new ZaliczkaFaktury("FZAL/1/2026", Dzien, null, zaliczka.Podsumowanie)], Dzien, Zasady, Teraz).Value;
        var o = Sprawdz("koncowa.xml", Kontekst(Wystaw(koncowa, "FKON/1/2026"), rachunek: Rachunek));
        o.Rodzaj.ShouldBe("ROZ");

        // Wiersze pokazują całe zamówienie, a do zapłaty zostaje reszta — zakup powstaje z sum.
        o.DoZakupu(null, null, null).Value.Pozycje!.Sum(p => p.Netto + p.Vat).ShouldBe(koncowa.BruttoRazem);
    }

    [Fact]
    public void Korekta_zaliczki_i_faktury_koncowej()
    {
        var zamowienie = Faktura(Klient, new DanePozycjiFaktury("Sklep internetowy", "szt.", 1m, 1000m, "23")) with { KwotaZaliczki = 615m };
        var zaliczka = Wystaw(Szkic(zamowienie, RodzajFaktury.Zaliczkowa), "FZAL/1/2026");
        var opust = new PrzyczynaKorekty("opust", CharakterPrzyczynyKorekty.Nastepcza, null);
        var korektaZaliczki = Korekta(zaliczka, zamowienie with { KwotaZaliczki = 492m, PrzyczynaKorekty = opust }, "KZAL/1/2026");
        var z = Sprawdz("korekta-zaliczki.xml", Kontekst(korektaZaliczki, przyczyna: "Opust lub obniżka ceny"));
        z.Rodzaj.ShouldBe("KOR_ZAL");
        z.BruttoRazem.ShouldBe(-123m);

        var koncowa = Wystaw(Domain.Dokumenty.Faktura.UtworzKolejnyWZamowieniu(
            new FakturaId(Guid.CreateVersion7()), "FKON", RodzajFaktury.Koncowa, zaliczka, [new ZaliczkaFaktury("FZAL/1/2026", Dzien, null, zaliczka.Podsumowanie)], Dzien, Zasady, Teraz).Value, "FKON/1/2026");
        var k = Korekta(koncowa, Faktura(Klient, new DanePozycjiFaktury("Sklep internetowy", "szt.", 1m, 900m, "23")) with { PrzyczynaKorekty = opust }, "KKON/1/2026");
        var o = Sprawdz("korekta-koncowej.xml", Kontekst(k, przyczyna: "Opust lub obniżka ceny"));
        o.Rodzaj.ShouldBe("KOR_ROZ");
        o.BruttoRazem.ShouldBe(-123m);
    }

    [Fact]
    public void Braki_w_danych_sa_zglaszane()
    {
        var bezNip = Szkic(Faktura(Klient with { Nip = "12345" }, new DanePozycjiFaktury("Usługa", null, 1m, 1m, "23")) with { Sprzedawca = Sprzedawca with { Nip = null } });
        Problemy(Kontekst(bezNip)).Select(p => p.Kod).ShouldBe(["szkic", "sprzedawca_nip", "nabywca_identyfikator"]);
        var zwolniona = Szkic(Faktura(Klient, new DanePozycjiFaktury("Usługa", null, 1m, 1m, "zw")));
        Problemy(new KontekstFa(zwolniona, Regula, Dzien.AddDays(-1))).Select(p => p.Kod).ShouldBe(["szkic", "data_przyszla", "podstawa_zwolnienia"]);
        var proforma = Szkic(Faktura(Klient, new DanePozycjiFaktury("Usługa", null, 1m, 1m, "23")), RodzajFaktury.Proforma);
        Problemy(Kontekst(proforma)).ShouldContain(p => p.Kod == "proforma" && p.Blokuje);
        Problemy(new KontekstFa(proforma, Regula with { Stawki = [] }, Dzien)).ShouldContain(p => p.Kod == "stawka" && p.Blokuje);
    }

    private static byte[] Wzorzec(Func<string, string>? zmiana = null) =>
        Encoding.UTF8.GetBytes((zmiana ?? (x => x))(File.ReadAllText(Path.Combine(Katalog(), "podstawowa.xml")).ReplaceLineEndings("\n")));

    private static IReadOnlyList<BladPlikuFa> Bledy(byte[] plik) => Uslugi.GetRequiredService<SprawdzaniePlikuFa>().Sprawdz(plik, Regula).Bledy;

    [Fact]
    public void Wymogi_KSeF_wobec_pliku()
    {
        Bledy(Wzorzec()).ShouldBeEmpty();
        Bledy([.. Encoding.UTF8.Preamble, .. Wzorzec()]).Select(b => b.Kod).ShouldBe(["bom"]);
        Bledy(Encoding.Latin1.GetBytes("<?xml version=\"1.0\" encoding=\"iso-8859-1\"?><Faktura><Fa>é</Fa></Faktura>")).Select(b => b.Kod).ShouldBe(["kodowanie", "inna_struktura"]);
        Bledy(Wzorzec(x => x.Replace("<Naglowek>", "<?x y?><Naglowek>", StringComparison.Ordinal))).ShouldContain(b => b.Kod == "instrukcja");
        Bledy(Wzorzec(x => x.Replace("Bank Testowy", "Bank\u0086", StringComparison.Ordinal))).ShouldContain(b => b.Kod == "znaki" && b.Element == "NazwaBanku");
        Bledy(new byte[Regula.MaksRozmiarZZalacznikiem + 1]).Select(b => b.Kod).ShouldBe(["rozmiar"]);
        Bledy(Wzorzec(x => x.Replace("Bank Testowy", new string('a', Regula.MaksRozmiar), StringComparison.Ordinal))).ShouldContain(b => b.Kod == "rozmiar");
        var schemat = Bledy(Wzorzec(x => x.Replace("<P_2>FV/1/2026</P_2>", string.Empty, StringComparison.Ordinal))).ShouldHaveSingleItem();
        schemat.Kod.ShouldBe("schemat");
        schemat.Linia.ShouldNotBeNull();
        Bledy("<a/>"u8.ToArray()).Select(b => b.Kod).ShouldBe(["nie_faktura"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nie xml")]
    [InlineData("<!DOCTYPE a [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><a>&x;</a>")]
    [InlineData("<!DOCTYPE a [<!ENTITY x \"xxxxxxxx\">]><a>&x;&x;</a>")]
    public void Niebezpieczny_lub_uszkodzony_xml_jest_odrzucany(string xml) => Bledy(Encoding.UTF8.GetBytes(xml)).Select(b => b.Kod).ShouldBe(["xml"]);

    [Fact]
    public void Zbyt_glebokie_zagniezdzenie_jest_odrzucane() =>
        Bledy(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("<a>", 5000)) + string.Concat(Enumerable.Repeat("</a>", 5000)))).Select(b => b.Kod).ShouldBe(["xml"]);

    [Fact]
    public void Zaplacona_faktura_przenosi_dzien_i_forme_zaplaty_do_zakupu()
    {
        var xml = XDocument.Parse(Encoding.UTF8.GetString(Wzorzec(x => x)));
        var fa = xml.Root!.Elements().Single(e => e.Name.LocalName == "Fa");
        var ns = fa.Name.Namespace;
        fa.Elements(ns + "Platnosc").Remove();
        fa.Add(new XElement(ns + "Platnosc", new XElement(ns + "Zaplacono", "1"), new XElement(ns + "DataZaplaty", "2026-12-18"), new XElement(ns + "FormaPlatnosci", "2")));
        var f = OdczytFa.Odczytaj(xml, Regula);

        var zakup = f.DoZakupu(null, null, new DateOnly(2026, 12, 20)).Value;
        (zakup.ZaplaconoDnia, zakup.FormaZaplaty).ShouldBe((new DateOnly(2026, 12, 18), "karta"));
        // Zapłata zapowiedziana na później jeszcze się nie wydarzyła.
        f.DoZakupu(null, null, new DateOnly(2026, 12, 17)).Value.ZaplaconoDnia.ShouldBeNull();
    }

    [Fact]
    public void Odczyt_nieznanych_danych_konczy_sie_uwaga_a_nie_bledem()
    {
        var xml = XDocument.Parse(Encoding.UTF8.GetString(Wzorzec(x => x.Replace("<P_12>23</P_12>", "<P_12>22</P_12>", StringComparison.Ordinal).Replace("<P_15>", "<P_15>9", StringComparison.Ordinal))));
        var f = OdczytFa.Odczytaj(xml, Regula);
        f.UwagiOdczytu.Select(u => u.Kod).ShouldContain("nieznana_stawka");
        f.UwagiOdczytu.Select(u => u.Kod).ShouldContain("suma_rozbiezna");
        // Wiersze nie zgadzają się ze stawkami, więc pozycje powstają z sum faktury.
        f.DoZakupu(null, null, null).Value.Pozycje!.Count.ShouldBe(3);
    }

    private static string Katalog()
    {
        var katalog = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(katalog!.FullName, "CLAUDE.md")))
        {
            katalog = katalog.Parent;
        }

        return Path.Combine(katalog.FullName, "tests", "MojeKpir.Application.UnitTests", "Ksef", "Golden");
    }

    private static void Porownaj(string nazwa, string xml)
    {
        var sciezka = Path.Combine(Katalog(), nazwa);
        if (Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(sciezka, xml);
        }

        xml.ShouldBe(File.ReadAllText(sciezka).ReplaceLineEndings("\n"), $"{nazwa} różni się od wzorca (UPDATE_SNAPSHOTS=1 odświeża)");
    }
}
