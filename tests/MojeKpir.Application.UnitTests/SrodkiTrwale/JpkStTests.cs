using System.Text.Json;
using System.Xml.Linq;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.SrodkiTrwale.Jpk;
using MojeKpir.Application.UnitTests.Kpir.Jpk;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SrodkiTrwale;
using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Application.UnitTests.SrodkiTrwale;

/// <summary>Etap 10c: JPK_ST (1) z kart ewidencji na prawdziwych regułach; golden files (<c>UPDATE_SNAPSHOTS=1</c>) i walidacja XSD schematem MF.</summary>
public sealed class JpkStTests
{
    private const string NumerKsef = "5260001246-20261005-ABCDEF-123456-7B";
    private static readonly DateTimeOffset Teraz = new(2027, 2, 15, 10, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Od = new(2026, 1, 1);
    private static readonly DateOnly Do = new(2026, 12, 31);
    private static readonly TenantId Tenant = new(Guid.Parse("018f0000-0000-7000-8000-000000000001"));
    private static readonly NaglowekSt Naglowek = new(
        "5261040828", "jan@example.com", "+48123456789", new PodatnikJpk("Jan", "Kowalski", new DateOnly(1980, 5, 10), "1471", false), CelZlozeniaJpk.Zlozenie, Od, Do, Teraz);

    private static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private static readonly RegulaJpkSt Regula = Wartosc<RegulaJpkSt>("st.jpk");
    private static readonly KontekstAmortyzacji Kontekst = new(
        Wartosc<IReadOnlyList<MetodaAmortyzacji>>("st.metody_amortyzacji"), Wartosc<IReadOnlyList<PozycjaWykazuStawek>>("st.wykaz_stawek"), _ => true, 1_000_000m);

    private static T Wartosc<T>(string klucz) => RuleDataSeeder.EmbeddedFiles([typeof(RuleDataSeeder).Assembly])
        .SelectMany(p => JsonDocument.Parse(p.Json).RootElement.EnumerateArray())
        .First(r => r.GetProperty("klucz").GetString() == klucz && r.GetProperty("obowiazujeOd").GetString() == "2026-01-01")
        .GetProperty("wartosc").Deserialize<T>(Opcje)!;

    private static DaneSrodkaTrwalego Dane(string numer, string nazwa, string? kst, string metoda, decimal wartosc, decimal? stawka = null) => new(
        kst is null ? RodzajSrodkaTrwalego.Wnip : RodzajSrodkaTrwalego.SrodekTrwaly, numer, nazwa, kst, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 15),
        wartosc, $"FV {numer}", metoda, StawkaWykazuProc: stawka, SposobNabycia: SposobNabyciaSrodka.FakturaVat);

    private static SrodekTrwaly Karta(DaneSrodkaTrwalego dane)
    {
        var wynik = SrodekTrwaly.Przyjmij(new SrodekTrwalyId(Guid.CreateVersion7()), Tenant, dane, Kontekst, Teraz);
        wynik.IsSuccess.ShouldBeTrue(wynik.IsFailure ? string.Join("; ", wynik.Error.Details?.SelectMany(d => d.Value) ?? [wynik.Error.Message]) : null);
        return wynik.Value;
    }

    /// <summary>Księguje odpisy planu po kolei do wskazanego miesiąca.</summary>
    private static SrodekTrwaly Nalicz(SrodekTrwaly s, int rok, int miesiac)
    {
        for (var m = MiesiacAmortyzacji.Z(s.PierwszyOdpis); m <= new MiesiacAmortyzacji(rok, miesiac); m = m.Nastepny())
        {
            if (s.DoZaksiegowania(m).Value is { } kwota)
            {
                s.DodajOdpis(m, kwota, Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
            }
        }

        return s;
    }

    private static List<SrodekTrwaly> Ewidencja()
    {
        var ulepszony = Nalicz(Karta(Dane("ST/2", "Serwer po rozbudowie", "487", "liniowa", 12000m, 30m)), 2026, 6);
        ulepszony.ZwiekszWartosc(new DateOnly(2026, 6, 20), 2400m, "FV 9/06/2026").IsSuccess.ShouldBeTrue();
        Nalicz(ulepszony, 2026, 12);

        var zlikwidowany = Nalicz(Karta(Dane("ST/5", "Drukarka", "487", "liniowa", 6000m, 30m)), 2026, 8);
        zlikwidowany.Zbyj(new DateOnly(2026, 8, 12), false, "Protokół 1/2026", PrzyczynaWykresleniaSrodka.Kradziez).IsSuccess.ShouldBeTrue();

        var sprzedany = Nalicz(Karta(Dane("ST/6", "Aparat", "487", "liniowa", 9000m, 30m)), 2026, 10);
        sprzedany.Zbyj(new DateOnly(2026, 10, 5), true, "FV 12/10/2026", null, NumerKsef).IsSuccess.ShouldBeTrue();

        return
        [
            Nalicz(Karta(Dane("ST/1", "Komputer", "487", "liniowa", 12000m, 30m) with { Wspolczynnik = 1.5m }), 2026, 12),
            ulepszony,
            Nalicz(Karta(Dane("ST/3", "Samochód ciężarowy", "742", "degresywna", 100000m, 20m) with { Wspolczynnik = 2m, SposobNabycia = SposobNabyciaSrodka.UmowaSprzedazy }), 2026, 12),
            Nalicz(Karta(Dane("ST/4", "Telefon", "629", "jednorazowa_niskocenna", 4000m)), 2026, 12),
            zlikwidowany,
            sprzedany,
            Nalicz(Karta(Dane("WN/1", "Licencja programu", null, "wnip_liniowa", 4800m) with { Wariant = "licencje_programy_prawa_autorskie", StawkaProc = 50m, DowodNabycia = null }), 2026, 12),
        ];
    }

    private static IReadOnlyList<XElement> Wiersze(string xml) => [.. XDocument.Parse(xml).Descendants(XName.Get("Wiersz", JpkStBudowniczy.PrzestrzenSchematu))];

    private static string? Pole(XElement wiersz, string nazwa) => wiersz.Descendants(XName.Get(nazwa, JpkStBudowniczy.PrzestrzenSchematu)).SingleOrDefault()?.Value;

    [Fact]
    public void Rok_ze_wszystkimi_rodzajami_srodkow_zgodny_z_golden_i_XSD()
    {
        var (wiersze, ostrzezenia) = WierszeEwidencji.Zbuduj(Ewidencja(), Regula, Od, Do);
        ostrzezenia.ShouldBeEmpty();
        var wynik = JpkStBudowniczy.Zbuduj(Regula, Naglowek, wiersze);

        wynik.LiczbaWierszy.ShouldBe(7);
        var w = Wiersze(wynik.Tresc);
        string? P(int i, string pole) => Pole(w[i], pole);
        // Liniowa ze współczynnikiem: 12000 × 45% / 12 = 450 zł od kwietnia do grudnia.
        (P(0, "G_9"), P(0, "G_10"), P(0, "G_11"), P(0, "G_14"), P(0, "G_15")).ShouldBe(("L", "30.00", "45.00", "4050.00", "4050.00"));
        // Ulepszenie w czerwcu: 300 zł × 3 miesiące, potem 360 zł × 6.
        (P(1, "G_12"), P(1, "G_13"), P(1, "G_17"), P(1, "G_14"), P(1, "G_11")).ShouldBe(("12000.00", "14400.00", "2400.00", "3060.00", null));
        (P(2, "G_6"), P(2, "G_9"), P(2, "G_10"), P(2, "G_11")).ShouldBe(("S", "D", "20.00", "40.00"));
        (P(3, "G_9"), P(3, "G_10"), P(3, "G_15")).ShouldBe(("J", "100.00", "4000.00"));
        (P(4, "G_18"), P(4, "G_19"), P(4, "G_20"), P(4, "G_21")).ShouldBe(("2026-08-12", "K", "Protokół 1/2026", null));
        (P(5, "G_18"), P(5, "G_19"), P(5, "G_20"), P(5, "G_21")).ShouldBe(("2026-10-05", "S", "FV 12/10/2026", NumerKsef));
        (P(6, "G_2"), P(6, "G_3"), P(6, "G_5"), P(6, "G_8"), P(6, "G_10")).ShouldBe((null, "2026-03-01", null, null, "50.00"));

        var sciezka = Path.Combine(Korzen(), "tests", "MojeKpir.Application.UnitTests", "SrodkiTrwale", "Golden", "rok.xml");
        if (Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(sciezka, wynik.Tresc);
        }

        wynik.Tresc.ShouldBe(File.ReadAllText(sciezka).ReplaceLineEndings("\n"));
        new XsdJpkSchemaValidatorDostep().Waliduj("ST/1", wynik.Tresc).ShouldBeEmpty();
    }

    [Fact]
    public void Plik_pokazuje_stan_na_koniec_okresu_a_pozniejsze_zdarzenia_go_nie_zmieniaja()
    {
        var karty = Ewidencja();
        var (polrocze, _) = WierszeEwidencji.Zbuduj(karty, Regula, Od, new DateOnly(2026, 5, 31));

        polrocze.Count.ShouldBe(7);
        polrocze.ShouldAllBe(w => w.Wykreslenie == null && w.WartoscZaktualizowana == null && w.ZmianaWartosci == null);
        polrocze[0].OdpisyNarastajaco.ShouldBe(900m);

        // Rok później: środki wykreślone w 2026 wypadają, a odpisy z 2026 są tylko w sumie narastającej.
        var (nastepny, ostrzezenia) = WierszeEwidencji.Zbuduj(karty, Regula, new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        nastepny.Select(w => w.Nazwa).ShouldBe(["Komputer", "Serwer po rozbudowie", "Samochód ciężarowy", "Telefon", "Licencja programu"]);
        (nastepny[0].OdpisyRoku, nastepny[0].OdpisyNarastajaco).ShouldBe((0m, 4050m));
        (nastepny[1].WartoscZaktualizowana, nastepny[1].ZmianaWartosci).ShouldBe((14400m, null));
        var zalegle = ostrzezenia.ShouldHaveSingleItem();
        zalegle.Kod.ShouldBe("jpk.ostrzezenie.st_zalegle_odpisy");
        zalegle.Argumenty!["numery"].ShouldBe("ST/1, ST/2, ST/3, WN/1");
    }

    [Fact]
    public void Brakujace_dane_ida_jako_inne_z_ostrzezeniem()
    {
        var karta = Nalicz(Karta(Dane("ST/9", "Skaner", "487", "liniowa", 1200m, 30m) with { SposobNabycia = null }), 2026, 5);
        karta.Zbyj(new DateOnly(2026, 5, 5), false, "Protokół").IsSuccess.ShouldBeTrue();
        var (wiersze, ostrzezenia) = WierszeEwidencji.Zbuduj([karta], Regula with { Metody = new Dictionary<string, string>() }, Od, Do);

        var w = wiersze.ShouldHaveSingleItem();
        (w.SposobNabycia, w.Metoda, w.Wykreslenie!.Przyczyna).ShouldBe(("I", "I", "I"));
        ostrzezenia.Select(o => o.Kod).ShouldBe(["jpk.ostrzezenie.st_sposob_nabycia", "jpk.ostrzezenie.st_przyczyna", "jpk.ostrzezenie.st_metoda"]);
        new XsdJpkSchemaValidatorDostep().Waliduj("ST/1", JpkStBudowniczy.Zbuduj(Regula, Naglowek with { Email = null, Telefon = null }, wiersze).Tresc).ShouldBeEmpty();
    }

    [Fact]
    public void Wykaz_przy_ryczalcie_ma_wezel_EWP_bez_metody_i_odpisow()
    {
        var wykaz = Wartosc<RegulaWykazuSt>("st.jpk_wykaz");
        var bezOdpisow = Karta(Dane("ST/8", "Monitor", "487", "liniowa", 11000m, 30m));
        var (wiersze, ostrzezenia) = WierszeEwidencji.Zbuduj([.. Ewidencja(), bezOdpisow], Regula, Od, Do, wykaz: true);

        ostrzezenia.ShouldBeEmpty();
        var wynik = JpkStBudowniczy.Zbuduj(Regula, Naglowek, wiersze, wykaz);
        var ns = XNamespace.Get(JpkStBudowniczy.PrzestrzenSchematu);
        var jpk = XDocument.Parse(wynik.Tresc).Root!;
        jpk.Descendants(ns + "ZnacznikST").Single().Value.ShouldBe("1");
        jpk.Element(ns + "PKPIR").ShouldBeNull();
        var w = jpk.Element(ns + "EWP")!.Elements(ns + "Wiersz").ToList();
        w.Count.ShouldBe(8);
        XElement Wiersz(string pole, string wartosc) => w.Single(x => Pole(x, pole) == wartosc);
        var (zlikwidowany, sprzedany, wnip) = (Wiersz("F_13", "K"), Wiersz("F_13", "S"), Wiersz("F_3", "2026-03-01"));
        (Pole(w[1], "F_7"), Pole(w[1], "F_9"), Pole(w[1], "F_10"), Pole(w[1], "F_11"), Pole(w[1], "F_16")).ShouldBe(("Serwer po rozbudowie", "30.00", "12000.00", "14400.00", "2"));
        (Pole(zlikwidowany, "F_12"), Pole(zlikwidowany, "F_13"), Pole(zlikwidowany, "F_14"), Pole(zlikwidowany, "F_15")).ShouldBe(("2026-08-12", "K", "Protokół 1/2026", null));
        (Pole(sprzedany, "F_13"), Pole(sprzedany, "F_15")).ShouldBe(("S", NumerKsef));
        (Pole(wnip, "F_2"), Pole(wnip, "F_3"), Pole(wnip, "F_8")).ShouldBe((null, "2026-03-01", null));
        new XsdJpkSchemaValidatorDostep().Waliduj("ST/1", wynik.Tresc).ShouldBeEmpty();
    }

    [Fact]
    public void Kazda_metoda_i_kazdy_kod_ma_odpowiednik_w_regule()
    {
        Kontekst.Metody.Select(m => m.Kod).Except(Regula.Metody.Keys).ShouldBeEmpty();
        Enum.GetValues<SposobNabyciaSrodka>().Except(Regula.SposobyNabycia.Keys).ShouldBeEmpty();
        Enum.GetValues<PrzyczynaWykresleniaSrodka>().Except(Regula.PrzyczynyWykreslenia.Keys).ShouldBeEmpty();
    }

    private static string Korzen()
    {
        var katalog = new DirectoryInfo(AppContext.BaseDirectory);
        while (katalog is not null && !File.Exists(Path.Combine(katalog.FullName, "MojeKpir.slnx")))
        {
            katalog = katalog.Parent;
        }

        return katalog!.FullName;
    }
}
