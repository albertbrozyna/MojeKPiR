using System.Text.Json;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Kpir.Jpk;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Jpk;
using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Application.UnitTests.Kpir.Jpk;

/// <summary>
/// Etap 07c: budowniczy XML JPK_PKPIR (3) na prawdziwych danych wzoru 2026 i reguły <c>kpir.jpk_pkpir</c> z plików reguł, golden files
/// (<c>UPDATE_SNAPSHOTS=1</c> odświeża) i walidacja XSD oficjalnym schematem MF każdego wygenerowanego pliku.
/// </summary>
public sealed class PkpirJpkBudowniczyTests
{
    private static readonly DateTimeOffset Teraz = new(2027, 2, 15, 10, 30, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new(Guid.Parse("018f0000-0000-7000-8000-000000000001"));
    private static readonly PodatnikJpk Podatnik = new("Jan", "Kowalski", new DateOnly(1980, 5, 10), "1471", false);
    private static readonly PodmiotJpk Podmiot = new("5261040828", "jan@example.com", "+48123456789", Podatnik);
    private static readonly XsdJpkSchemaValidatorDostep Walidator = new();

    private static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    internal static (WzorKpir Wzor, RegulaJpkPkpir Regula) Dane2026() => (Regula<WzorKpir>("kpir.wzor"), Regula<RegulaJpkPkpir>("kpir.jpk_pkpir"));

    private static T Regula<T>(string klucz)
    {
        foreach (var (_, json) in RuleDataSeeder.EmbeddedFiles([typeof(RuleDataSeeder).Assembly]))
        {
            foreach (var rekord in JsonDocument.Parse(json).RootElement.EnumerateArray())
            {
                var od = DateOnly.Parse(rekord.GetProperty("obowiazujeOd").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
                if (rekord.GetProperty("klucz").GetString() == klucz && od == new DateOnly(2026, 1, 1))
                {
                    return rekord.GetProperty("wartosc").Deserialize<T>(Opcje)!;
                }
            }
        }

        throw new InvalidOperationException(klucz);
    }

    private static WpisKpir Zaksiegowany(WzorKpir wzor, int lp, DaneWpisuKpir dane)
    {
        var wynik = WpisKpir.Utworz(new WpisKpirId(Guid.CreateVersion7()), Tenant, wzor, dane, null, Teraz);
        wynik.IsSuccess.ShouldBeTrue(wynik.IsFailure ? string.Join("; ", wynik.Error.Details?.Select(d => $"{d.Key}: {string.Join(",", d.Value)}") ?? []) : null);
        wynik.Value.Zaksieguj(lp, lp, Teraz).IsSuccess.ShouldBeTrue();
        return wynik.Value;
    }

    private static DaneWpisuKpir Dowod(DateOnly data, Dictionary<string, string?> teksty, Dictionary<string, decimal> kwoty, bool zbiorczy = false, string? kraj = null) =>
        new(data, zbiorczy, teksty, kraj, kwoty);

    private static List<WpisKpir> Marzec(WzorKpir wzor) =>
    [
        Zaksiegowany(wzor, 1, Dowod(
            new DateOnly(2026, 3, 5),
            new() { ["numer_dowodu"] = "FV 1/03/2026", ["identyfikator_podatkowy"] = "526-104-08-28", ["opis_zdarzenia"] = "Sprzedaż usług programistycznych" },
            new() { ["przychod_sprzedaz"] = 1230m })),
        Zaksiegowany(wzor, 2, Dowod(
            new DateOnly(2026, 3, 10),
            new()
            {
                ["numer_ksef"] = "5260001246-20260105-ABCDEF-123456-7B", ["kontrahent_nazwa"] = "ACME Sp. z o.o.", ["kontrahent_adres"] = "ul. Długa 1, 00-001 Warszawa",
                ["opis_zdarzenia"] = "Zakup materiałów biurowych",
            },
            new() { ["zakup_towarow"] = 500.50m, ["koszty_uboczne"] = 20m })),
        Zaksiegowany(wzor, 3, Dowod(
            new DateOnly(2026, 3, 20),
            new() { ["numer_dowodu"] = "WB 3/2026", ["identyfikator_podatkowy"] = "DE123456789", ["opis_zdarzenia"] = "Licencja na oprogramowanie", ["koszty_br_opis"] = "Licencja narzędzi badawczych" },
            new() { ["pozostale_wydatki"] = 99.99m, ["koszty_br_wartosc"] = 99.99m, ["kolumna_wolna"] = 1.01m },
            kraj: "DE")),
        Zaksiegowany(wzor, 4, Dowod(
            new DateOnly(2026, 3, 31),
            new() { ["opis_zdarzenia"] = "Sprzedaż detaliczna — zestawienie miesięczne", ["uwagi"] = "Przychód faktycznie otrzymany" },
            new() { ["przychod_sprzedaz"] = 3000m, ["przychod_pozostaly"] = 15.25m }, zbiorczy: true)),
    ];

    private static WejscieJpkPkpir Wejscie(
        WzorKpir wzor, RegulaJpkPkpir regula, IReadOnlyList<WpisKpir> wpisy, DateOnly od, DateOnly @do, byte cel, InfoPkpir? info = null, IReadOnlyList<SpisWCiaguRoku>? spisy = null) =>
        new(wzor, regula, wpisy, spisy ?? [], info ?? new InfoPkpir(0m, 0m, 619.50m, 4890.75m), Podmiot, cel, od, @do, Teraz);

    private static string KorzenRepozytorium()
    {
        var katalog = new DirectoryInfo(AppContext.BaseDirectory);
        while (katalog is not null && !File.Exists(Path.Combine(katalog.FullName, "MojeKpir.slnx")))
        {
            katalog = katalog.Parent;
        }

        return katalog?.FullName ?? throw new InvalidOperationException("Nie znaleziono korzenia repozytorium.");
    }

    private static void PorownajZGolden(string nazwa, string xml)
    {
        var sciezka = Path.Combine(KorzenRepozytorium(), "tests", "MojeKpir.Application.UnitTests", "Kpir", "Jpk", "Golden", nazwa);
        if (Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(sciezka, xml);
        }

        File.Exists(sciezka).ShouldBeTrue($"Brak golden file {nazwa} — uruchom z UPDATE_SNAPSHOTS=1");
        xml.ShouldBe(File.ReadAllText(sciezka).ReplaceLineEndings("\n"), $"{nazwa} różni się od wzorca (UPDATE_SNAPSHOTS=1 odświeża)");
        Walidator.Waliduj("PKPIR/3", xml).ShouldBeEmpty($"{nazwa} musi być zgodny ze schematem XSD");
    }

    [Fact]
    public void Miesiac_typowy_na_zadanie_zgodny_z_golden_i_XSD()
    {
        var (wzor, regula) = Dane2026();
        var wynik = PkpirJpkBudowniczy.Zbuduj(Wejscie(wzor, regula, Marzec(wzor), new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), CelZlozeniaJpk.NaZadanie));

        wynik.IsSuccess.ShouldBeTrue(wynik.IsFailure ? wynik.Error.Message : null);
        wynik.Value.LiczbaWierszy.ShouldBe(4);
        wynik.Value.SumaPrzychodow.ShouldBe(4245.25m);
        wynik.Value.KodSystemowy.ShouldBe("JPK_PKPIR (3)");
        wynik.Value.Tresc.ShouldNotContain("K_9A");
        wynik.Value.Tresc.ShouldNotContain("K_14A");
        wynik.Value.Tresc.ShouldNotContain("Rolnik_PIT");
        wynik.Value.Tresc.ShouldNotContain("SumaPrzychodow2");
        wynik.Value.Ostrzezenia.Select(o => o.Kod).ShouldBe(["jpk.ostrzezenie.uzupelniono_pola"]);
        PorownajZGolden("miesiac-typowy.xml", wynik.Value.Tresc);
    }

    [Fact]
    public void Uzupelnienie_pol_obowiazkowych_pochodzi_z_reguly_a_ich_brak_w_regule_to_blad()
    {
        var (wzor, regula) = Dane2026();
        var wpisy = Marzec(wzor);

        var bezUzupelnien = PkpirJpkBudowniczy.Zbuduj(
            Wejscie(wzor, regula with { UzupelnienieBrakow = new Dictionary<string, string> { ["K_3A"] = "Brak" } }, wpisy, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), 0));
        bezUzupelnien.IsFailure.ShouldBeTrue();
        bezUzupelnien.Error.Code.ShouldBe("kpir.jpk_brak_pola_obowiazkowego");

        var inne = PkpirJpkBudowniczy.Zbuduj(
            Wejscie(wzor, regula with { UzupelnienieBrakow = new Dictionary<string, string> { ["K_3A"] = "n/d", ["K_5A"] = "n/d", ["K_5B"] = "n/d" } }, wpisy, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), 0));
        inne.IsSuccess.ShouldBeTrue();
        inne.Value.Tresc.ShouldContain("<K_5A>n/d</K_5A>");
        inne.Value.Tresc.ShouldNotContain("Nie dotyczy");
        Walidator.Waliduj("PKPIR/3", inne.Value.Tresc).ShouldBeEmpty();
    }

    [Fact]
    public void Storno_ma_kwoty_ujemne_i_wlasna_liczbe_porzadkowa()
    {
        var (wzor, regula) = Dane2026();
        var oryginal = Zaksiegowany(wzor, 1, Dowod(
            new DateOnly(2026, 4, 2),
            new() { ["numer_dowodu"] = "FV 7/04/2026", ["kontrahent_nazwa"] = "Klient SA", ["kontrahent_adres"] = "ul. Prosta 5, 00-838 Warszawa", ["opis_zdarzenia"] = "Sprzedaż towarów" },
            new() { ["przychod_sprzedaz"] = 800m }));
        var storno = WpisKpir.Storno(new WpisKpirId(Guid.CreateVersion7()), oryginal, wzor, new DateOnly(2026, 4, 3), "Pomyłka w kwocie", 2, 2, Teraz);
        storno.IsSuccess.ShouldBeTrue();
        var korekta = Zaksiegowany(wzor, 3, Dowod(
            new DateOnly(2026, 4, 3),
            new() { ["numer_dowodu"] = "FV 7/04/2026 kor.", ["kontrahent_nazwa"] = "Klient SA", ["kontrahent_adres"] = "ul. Prosta 5, 00-838 Warszawa", ["opis_zdarzenia"] = "Sprzedaż towarów po korekcie" },
            new() { ["przychod_sprzedaz"] = 650m }));

        var wynik = PkpirJpkBudowniczy.Zbuduj(Wejscie(wzor, regula, [oryginal, storno.Value, korekta], new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30), 0, new InfoPkpir(0m, 0m, 0m, 650m)));

        wynik.IsSuccess.ShouldBeTrue(wynik.IsFailure ? wynik.Error.Message : null);
        wynik.Value.SumaPrzychodow.ShouldBe(650m);
        wynik.Value.Tresc.ShouldContain("<K_9>-800.00</K_9>");
        wynik.Value.Ostrzezenia.ShouldBeEmpty();
        PorownajZGolden("storno.xml", wynik.Value.Tresc);
    }

    [Fact]
    public void Rok_ze_spisem_ma_PKPIRInfo_i_wezly_PKPIRSpis_i_cel_zlozenia()
    {
        var (wzor, regula) = Dane2026();
        var spisy = new[] { new SpisWCiaguRoku(new DateOnly(2026, 9, 30), 1800m), new SpisWCiaguRoku(new DateOnly(2026, 6, 30), 1500.40m) };
        var wynik = PkpirJpkBudowniczy.Zbuduj(Wejscie(
            wzor, regula, Marzec(wzor), new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), CelZlozeniaJpk.Zlozenie, new InfoPkpir(1000m, 2500m, 619.50m, 3395.25m), spisy));

        wynik.IsSuccess.ShouldBeTrue(wynik.IsFailure ? wynik.Error.Message : null);
        wynik.Value.Tresc.ShouldContain("<CelZlozenia>1</CelZlozenia>");
        wynik.Value.Tresc.IndexOf("<P_5A>2026-06-30</P_5A>", StringComparison.Ordinal).ShouldBeLessThan(wynik.Value.Tresc.IndexOf("<P_5A>2026-09-30</P_5A>", StringComparison.Ordinal));
        PorownajZGolden("rok-ze-spisem.xml", wynik.Value.Tresc);
    }

    [Fact]
    public void Kasowy_PIT_i_pominiete_dane_kontaktowe()
    {
        var (wzor, regula) = Dane2026();
        var wejscie = Wejscie(wzor, regula, Marzec(wzor), new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), 0) with
        {
            Podmiot = new PodmiotJpk("5261040828", null, null, Podatnik with { KasowyPit = true }),
        };
        var wynik = PkpirJpkBudowniczy.Zbuduj(wejscie);

        wynik.IsSuccess.ShouldBeTrue();
        wynik.Value.Tresc.ShouldContain("<Kasowy_PIT>1</Kasowy_PIT>");
        wynik.Value.Tresc.ShouldNotContain("<Email>");
        Walidator.Waliduj("PKPIR/3", wynik.Value.Tresc).ShouldBeEmpty();
    }

    [Fact]
    public void Pusta_ksiega_jest_odrzucona_bo_schemat_wymaga_wiersza()
    {
        var (wzor, regula) = Dane2026();
        var wynik = PkpirJpkBudowniczy.Zbuduj(Wejscie(wzor, regula, [], new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), 1));

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Code.ShouldBe("kpir.jpk_pusta_ksiega");
    }

    [Fact]
    public void Nieznane_pole_JPK_we_wzorze_to_blad()
    {
        var (wzor, regula) = Dane2026();
        var zlyWzor = wzor with { Pola = [.. wzor.Pola.Select(p => p.Kod == "uwagi" ? p with { PolaJpk = ["K_99"] } : p)] };

        var mapowanie = PkpirJpkBudowniczy.Zbuduj(Wejscie(zlyWzor, regula, Marzec(wzor), new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), 0));

        mapowanie.Error.Code.ShouldBe("kpir.jpk_mapowanie");
    }

    [Fact]
    public void Walidator_XSD_wskazuje_wiersz_ksiegi_w_ktorym_jest_blad()
    {
        var (wzor, regula) = Dane2026();
        var dlugi = Zaksiegowany(wzor, 7, Dowod(
            new DateOnly(2026, 5, 5), new() { ["numer_dowodu"] = "K 1", ["kontrahent_nazwa"] = "X", ["kontrahent_adres"] = "Y", ["opis_zdarzenia"] = new string('a', 300) },
            new() { ["pozostale_wydatki"] = 10m }));
        var wynik = PkpirJpkBudowniczy.Zbuduj(Wejscie(wzor, regula, [dlugi], new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31), 0));
        wynik.IsSuccess.ShouldBeTrue();

        var bledy = Walidator.Waliduj("PKPIR/3", wynik.Value.Tresc);

        bledy.ShouldNotBeEmpty();
        bledy.ShouldContain(b => b.Wiersz == 7);
        Walidator.Waliduj("PKPIR/3", "<nie-xml").ShouldHaveSingleItem().Wiersz.ShouldBeNull();
        Walidator.Obsluguje("PKPIR/3").ShouldBeTrue();
        Walidator.Obsluguje("V7M/1").ShouldBeFalse();
    }
}

/// <summary>Walidator XSD z Infrastruktury (klasa wewnętrzna) udostępniony testom przez interfejs.</summary>
internal sealed class XsdJpkSchemaValidatorDostep : IJpkSchemaValidator
{
    private readonly IJpkSchemaValidator _walidator = (IJpkSchemaValidator)Activator.CreateInstance(
        typeof(JpkInfrastructureExtensions).Assembly.GetType("MojeKpir.Infrastructure.Jpk.XsdJpkSchemaValidator")!, nonPublic: true)!;

    public bool Obsluguje(string kodSchematu) => _walidator.Obsluguje(kodSchematu);

    public IReadOnlyList<BladSchematuJpk> Waliduj(string kodSchematu, string tresc) => _walidator.Waliduj(kodSchematu, tresc);
}
