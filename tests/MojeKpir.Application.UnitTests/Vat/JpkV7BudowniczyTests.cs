using System.Text.Json;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.UnitTests.Kpir.Jpk;
using MojeKpir.Application.Vat.Jpk;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Vat;
using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Application.UnitTests.Vat;

/// <summary>
/// Etap 08b: budowniczy JPK_V7M/JPK_V7K na regule <c>vat.jpk_v7</c> z plików danych — golden files (<c>UPDATE_SNAPSHOTS=1</c> odświeża)
/// i walidacja każdego pliku oficjalnym schematem XSD.
/// </summary>
public sealed class JpkV7BudowniczyTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
    private static readonly PodatnikJpk Podatnik = new("Jan", "Kowalski", new DateOnly(1980, 5, 10), "1471", false);
    private static readonly StronaFaktury Klient = new("Klient SA", "1234563218", "PL", "Krzywa 2", null);
    private static readonly ZasadyRozliczeniaVat Zasady = new(25, 0, 3, 2, [new TerminZwrotuVat("25_dni_vat", 25, "")]);
    private static readonly XsdJpkSchemaValidatorDostep Walidator = new();

    private static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web);

    private static readonly RegulaJpkV7 Regula = RuleDataSeeder.EmbeddedFiles([typeof(RuleDataSeeder).Assembly])
        .SelectMany(f => JsonDocument.Parse(f.Json).RootElement.EnumerateArray()).Single(r => r.GetProperty("klucz").GetString() == "vat.jpk_v7")
        .GetProperty("wartosc").Deserialize<RegulaJpkV7>(Opcje)!;

    private static ZapisVat Zapis(RejestrVat rejestr, string numer, StronaFaktury? strona, string? ksef, DateOnly? operacja, params StawkaZapisuVat[] stawki) =>
        ZapisVat.Utworz(
            new ZapisVatId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()),
            new DaneZapisuVat(rejestr, Guid.CreateVersion7(), "FV", numer, ksef, new DateOnly(2026, 9, 10), strona, stawki, operacja), "ogolna", new DateOnly(2026, 9, 10), null, null, Teraz);

    private static List<ZapisVat> Przyklad()
    {
        var oznaczona = Zapis(RejestrVat.Sprzedaz, "FV/1", Klient, null, new DateOnly(2026, 9, 8), new StawkaZapisuVat("23", 1000.40m, 230.09m, 0m), new StawkaZapisuVat("8", 100m, 8m, 0m));
        oznaczona.Oznacz(new OznaczeniaJpkVat("DI", null, ["GTU_12", "TP"])).IsSuccess.ShouldBeTrue();
        return
        [
            oznaczona,
            Zapis(RejestrVat.Sprzedaz, "FV/2", null, null, null, new StawkaZapisuVat("5", 10m, 0.50m, 0m), new StawkaZapisuVat("0", 20m, 0m, 0m), new StawkaZapisuVat("zw", 30m, 0m, 0m)),
            Zapis(RejestrVat.Sprzedaz, "KOR/1", Klient, null, null, new StawkaZapisuVat("23", -100m, -23m, 0m)),
            Zapis(
                RejestrVat.Zakup, "Z/1", Klient, "1234563218-20260910-0123456789AB-CD", new DateOnly(2026, 9, 12), new StawkaZapisuVat("23", 2000m, 460m, 460m, true),
                new StawkaZapisuVat("23", 100m, 23m, 11.50m), new StawkaZapisuVat("8", 50m, 4m, 4m)),
        ];
    }

    private static string Zbuduj(RodzajOkresu rozliczanie, byte cel, List<ZapisVat>? zapisy, DeklaracjaV7? deklaracja)
    {
        var wynik = JpkV7Budowniczy.Zbuduj(new WejscieJpkV7(
            Regula, rozliczanie, new DateOnly(2026, 9, 1), cel, "5260250274", "jan@example.com", "+48123456789", Podatnik, zapisy, deklaracja, Teraz));
        wynik.IsSuccess.ShouldBeTrue();
        Walidator.Waliduj(rozliczanie == RodzajOkresu.Miesiac ? "V7M/3" : "V7K/3", wynik.Value.Tresc).ShouldBeEmpty();
        return wynik.Value.Tresc;
    }

    private static KwotyRozliczeniaVat Kwoty(List<ZapisVat> zapisy, decimal zPrzeniesienia, DyspozycjaNadwyzkiVat dyspozycja) =>
        KwotyRozliczeniaVat.Oblicz(zapisy, zPrzeniesienia, dyspozycja, Zasady).Value;

    [Fact]
    public void Miesieczny_ze_zwrotem_i_uzasadnieniem_korekty()
    {
        var zapisy = Przyklad();
        var kwoty = Kwoty(zapisy, 100m, new DyspozycjaNadwyzkiVat(200m, "25_dni_vat"));
        Porownaj("v7m-korekta-zwrot.xml", Zbuduj(RodzajOkresu.Miesiac, CelZlozeniaJpk.Korekta, zapisy, new DeklaracjaV7(kwoty, null, "Pominięta faktura")));
    }

    [Fact]
    public void Kwartalny_z_deklaracja_i_bez()
    {
        var zapisy = Przyklad();
        Porownaj("v7k-kwartal.xml", Zbuduj(RodzajOkresu.Kwartal, CelZlozeniaJpk.Zlozenie, zapisy, new DeklaracjaV7(Kwoty(zapisy, 0m, new DyspozycjaNadwyzkiVat(0m, null)), 3, null)));
        Porownaj("v7k-pusty-miesiac.xml", Zbuduj(RodzajOkresu.Kwartal, CelZlozeniaJpk.Zlozenie, [], null));
    }

    [Fact]
    public void Kazdy_kod_ze_slownika_jest_poprawny_w_schemacie()
    {
        foreach (var typ in Regula.TypySprzedazy)
        {
            var z = Przyklad()[1];
            z.Oznacz(new OznaczeniaJpkVat("OFF", typ, Regula.Procedury)).IsSuccess.ShouldBeTrue();
            Zbuduj(RodzajOkresu.Miesiac, CelZlozeniaJpk.Zlozenie, [z], null);
        }

        foreach (var typ in Regula.TypyZakupu)
        {
            var z = Przyklad()[3];
            z.Oznacz(new OznaczeniaJpkVat(null, typ, [])).IsSuccess.ShouldBeTrue();
            Zbuduj(RodzajOkresu.Miesiac, CelZlozeniaJpk.Zlozenie, [z], null);
        }

        var gtu = Przyklad()[0];
        gtu.Oznacz(new OznaczeniaJpkVat(null, null, Regula.KodyTowarow)).IsSuccess.ShouldBeTrue();
        Zbuduj(RodzajOkresu.Miesiac, CelZlozeniaJpk.Zlozenie, [gtu], null);
    }

    [Fact]
    public void Korekta_odliczenia_trafia_do_wlasnych_pol_wiersza_i_deklaracji()
    {
        var korekta = Zapis(RejestrVat.Zakup, "KOREKTA VAT WA1 2026-09", null, null, null, new StawkaZapisuVat("", 0m, 0m, -1234.56m, true, true));
        korekta.Oznacz(new OznaczeniaJpkVat("DI", "WEW", [])).IsSuccess.ShouldBeTrue();
        List<ZapisVat> zapisy = [.. Przyklad(), korekta];
        var xml = Zbuduj(RodzajOkresu.Miesiac, CelZlozeniaJpk.Zlozenie, zapisy, new DeklaracjaV7(Kwoty(zapisy, 0m, new DyspozycjaNadwyzkiVat(0m, null)), null, null));
        xml.ShouldContain("K_44>-1234.56<");
        xml.ShouldContain("P_44>-1235<");
        xml.ShouldContain("DokumentZakupu>WEW<");
        xml.ShouldNotContain("P_45>");
    }

    [Fact]
    public void Kazdy_termin_zwrotu_i_nieznana_stawka()
    {
        var kwoty = Kwoty(Przyklad(), 0m, new DyspozycjaNadwyzkiVat(10m, "25_dni_vat"));
        foreach (var termin in Regula.TerminyZwrotu.Keys)
        {
            Zbuduj(RodzajOkresu.Miesiac, CelZlozeniaJpk.Zlozenie, [], new DeklaracjaV7(kwoty with { TerminZwrotu = termin }, null, null));
        }

        var obca = Zapis(RejestrVat.Sprzedaz, "FV/9", Klient, null, null, new StawkaZapisuVat("22", 1m, 0.22m, 0m));
        JpkV7Budowniczy.Zbuduj(new WejscieJpkV7(Regula, RodzajOkresu.Miesiac, new DateOnly(2026, 9, 1), 1, "5260250274", "a@b.pl", null, Podatnik, [obca], null, Teraz))
            .Error.Code.ShouldBe("vat.jpk_brak_mapowania");
    }

    private static void Porownaj(string nazwa, string xml)
    {
        var katalog = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(katalog!.FullName, "CLAUDE.md")))
        {
            katalog = katalog.Parent;
        }

        var sciezka = Path.Combine(katalog.FullName, "tests", "MojeKpir.Application.UnitTests", "Vat", "Golden", nazwa);
        if (Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(sciezka, xml);
        }

        xml.ShouldBe(File.ReadAllText(sciezka).ReplaceLineEndings("\n"), $"{nazwa} różni się od wzorca (UPDATE_SNAPSHOTS=1 odświeża)");
    }
}
