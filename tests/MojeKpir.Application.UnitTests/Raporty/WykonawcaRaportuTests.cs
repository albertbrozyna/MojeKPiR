using Microsoft.Extensions.Options;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;
using NSubstitute;

namespace MojeKpir.Application.UnitTests.Raporty;

/// <summary>Raport opisany danymi (ADR-102): grupowanie, waluty, filtry z pytaniem, uprawnienia pól, limity i walidacja definicji.</summary>
public sealed class WykonawcaRaportuTests
{
    private static readonly RaportyOptions Opcje = new() { MaksRekordowZrodla = 6 };

    private sealed class Kalendarz : IBusinessCalendar
    {
        public DateOnly Today() => new(2026, 5, 20);

        public DateOnly ToBusinessDate(DateTimeOffset instant) => DateOnly.FromDateTime(instant.UtcDateTime);
    }

    private sealed class Zrodlo(params object?[][] dane) : IReportSource
    {
        private static readonly string[] Klucze = ["data", "kto", "rodzaj", "waluta", "kwota", "zl", "tajne"];

        public ReportSourceQuery? Zapytanie { get; private set; }

        public string Code => "test";

        public string Name => "Test";

        public string Description => "Test";

        public string RequiredPermission => "test.odczyt";

        public string? PeriodField => "data";

        public Task<IReadOnlyList<ReportSourceField>> FieldsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ReportSourceField>>(
        [
            new("data", "Data", ReportColumnType.Date), new("kto", "Kto", ReportColumnType.Text), new("rodzaj", "Rodzaj", ReportColumnType.Text, Options: [new("s", "Sprzedaż"), new("z", "Zakup")]),
            new("waluta", "Waluta", ReportColumnType.Text), new("kwota", "Kwota", ReportColumnType.Money, Summable: true, CurrencyField: "waluta"),
            new("zl", "Złote", ReportColumnType.Money, Summable: true, EmptyMeansUnknown: true), new("tajne", "Tajne", ReportColumnType.Text, RequiredPermission: "test.tajne"),
        ]);

        public Task<IReadOnlyList<IReadOnlyList<object?>>> RowsAsync(ReportSourceQuery query, CancellationToken cancellationToken)
        {
            Zapytanie = query;
            return Task.FromResult<IReadOnlyList<IReadOnlyList<object?>>>([.. dane.Select(w => (IReadOnlyList<object?>)[.. query.Fields.Select(f => w[Array.IndexOf(Klucze, f)])])]);
        }
    }

    private static object?[][] Dane() =>
    [
        [new DateOnly(2026, 1, 5), "Żaba", "s", "PLN", 10m, 10m, "x"],
        [new DateOnly(2026, 1, 9), "alfa", "s", "EUR", 5m, null, "x"],
        [new DateOnly(2026, 2, 1), "alfa", "z", "PLN", 7m, 7m, null],
        [new DateOnly(2026, 4, 1), null, "s", "PLN", 2.55m, 2.55m, null],
    ];

    private static WykonawcaRaportu Wykonawca(Zrodlo zrodlo) =>
        new(new ReportSources([zrodlo]), Options.Create(Opcje), new Kalendarz(), Tlumacz());

    private static ITranslator Tlumacz()
    {
        var t = Substitute.For<ITranslator>();
        t.Culture.Returns(System.Globalization.CultureInfo.GetCultureInfo("pl-PL"));
        t.T(Arg.Any<string>(), Arg.Any<object?[]>()).Returns(c => c.Arg<string>());
        return t;
    }

    private static async Task<Result<ReportResult>> WykonajAsync(DefinicjaRaportu d, Zrodlo? zrodlo = null, Dictionary<string, string?>? parametry = null, params string[] uprawnienia)
    {
        zrodlo ??= new Zrodlo(Dane());
        var w = Wykonawca(zrodlo);
        var ct = TestContext.Current.CancellationToken;
        var wartosci = ReportParameterBinder.Bind(w.Parametry(d, zrodlo, await w.PolaAsync(zrodlo, ct)), parametry);
        wartosci.IsSuccess.ShouldBeTrue();
        return await w.WykonajAsync(d, wartosci.Value, new ReportRunContext(100, u => u == "test.odczyt" || uprawnienia.Contains(u)), ct);
    }

    private static List<string> Wiersze(Result<ReportResult> r)
    {
        r.IsSuccess.ShouldBeTrue(r.IsFailure ? r.Error.ToString() : null);
        return [.. r.Value.Rows.Select(Tekst)];
    }

    private static string Tekst(IReadOnlyList<object?> w) => string.Join('|', w.Select(k => Convert.ToString(k, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public async Task Grupuje_miesiacami_i_walutami_a_podsumowanie_nie_miesza_walut()
    {
        DefinicjaRaportu d = new("test", [new("data", Przedzial: "miesiac"), new("waluta"), new("kwota", "suma"), new("kwota", "srednia"), new("kto", "liczba")], Wykres: true);
        var r = await WykonajAsync(d);
        Wiersze(r).ShouldBe(["2026-01|EUR|5|5|1", "2026-01|PLN|10|10|1", "2026-02|PLN|7|7|1", "2026-04|PLN|2.55|2.55|0"]);
        Tekst(r.Value.Totals!).ShouldBe("||||3"); // dwie waluty — bez sumy kwot
        r.Value.Chart!.Categories.ShouldBe(["data.miesiac", "waluta"]);
        r.Value.Chart.Series.ShouldBe(["kwota.suma", "kwota.srednia"]);

        Tekst((await WykonajAsync(d with { Filtry = [new("waluta", "rowne", ["PLN"])] })).Value.Totals!).ShouldBe("||19.55|6.52|2");
    }

    [Fact]
    public async Task Suma_z_nieznana_kwota_jest_pusta_a_nie_zanizona()
    {
        var r = await WykonajAsync(new DefinicjaRaportu("test", [new("kto"), new("zl", "suma")]));
        Wiersze(r).ShouldBe(["alfa|", "Żaba|10", "|2.55"]);
        r.Value.Totals![1].ShouldBeNull();
    }

    [Fact]
    public async Task Lista_pokazuje_etykiety_wartosci_i_sortuje_puste_na_koncu()
    {
        DefinicjaRaportu d = new("test", [new("kto"), new("rodzaj"), new("zl")], Sortowanie: [new(0, Malejaco: true)]);
        Wiersze(await WykonajAsync(d)).ShouldBe(["Żaba|Sprzedaż|10", "alfa|Sprzedaż|", "alfa|Zakup|7", "|Sprzedaż|2.55"]);
    }

    [Fact]
    public async Task Filtr_z_pytaniem_jest_parametrem_a_pusta_odpowiedz_go_wylacza()
    {
        DefinicjaRaportu d = new("test", [new("kto"), new("zl")], [new("zl", "miedzy", ["3", "8"], Pytaj: true), new("rodzaj", "rowne", Pytaj: true)]);
        var zrodlo = new Zrodlo(Dane());
        var parametry = Wykonawca(zrodlo).Parametry(d, zrodlo, await zrodlo.FieldsAsync(TestContext.Current.CancellationToken));
        parametry.Select(p => (p.Name, p.Default)).ShouldBe([("od", "2026-01-01"), ("do", "2026-12-31"), ("filtr1", "3"), ("filtr1_do", "8"), ("filtr2", null)]);
        parametry[^1].Type.ShouldBe(ReportParameterType.Choice);

        Wiersze(await WykonajAsync(d)).ShouldBe(["alfa|7"]);
        Wiersze(await WykonajAsync(d, parametry: new() { ["filtr1"] = "2.55", ["filtr1_do"] = "100", ["filtr2"] = "s" })).ShouldBe(["Żaba|10", "|2.55"]);
        Wiersze(await WykonajAsync(d with { Filtry = [new("rodzaj", "rowne", Pytaj: true)] })).Count.ShouldBe(4);
    }

    [Theory]
    [InlineData("kto", "zawiera", "ALF", 2)]
    [InlineData("kto", "zaczyna", "ż", 1)]
    [InlineData("kto", "rozne", "alfa", 2)]
    [InlineData("kto", "puste", null, 1)]
    [InlineData("kto", "niepuste", null, 3)]
    [InlineData("zl", "wieksze", "7", 1)]
    [InlineData("zl", "nie_mniejsze", "7", 2)]
    [InlineData("zl", "mniejsze", "7", 1)]
    [InlineData("zl", "nie_wieksze", "7", 2)]
    [InlineData("data", "wieksze", "2026-01-31", 2)]
    public async Task Operatory(string pole, string op, string? wartosc, int ile) =>
        Wiersze(await WykonajAsync(new DefinicjaRaportu("test", [new("data")], [new(pole, op, wartosc is null ? null : [wartosc])]))).Count.ShouldBe(ile);

    [Fact]
    public async Task Pole_z_uprawnieniem_jest_sprawdzane_przy_wykonaniu_takze_w_filtrze()
    {
        DefinicjaRaportu kolumna = new("test", [new("tajne")]);
        DefinicjaRaportu filtr = new("test", [new("kto")], [new("tajne", "rowne", ["x"])]);
        (await WykonajAsync(kolumna)).Error.Code.ShouldBe("raporty.pole_niedostepne");
        (await WykonajAsync(filtr)).Error.Code.ShouldBe("raporty.pole_niedostepne");
        Wiersze(await WykonajAsync(filtr, uprawnienia: "test.tajne")).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Za_duzo_rekordow_to_blad_a_nie_obcieta_suma()
    {
        var zrodlo = new Zrodlo([.. Enumerable.Range(0, 7).Select(_ => Dane()[0])]);
        (await WykonajAsync(new DefinicjaRaportu("test", [new("zl", "suma")]), zrodlo)).Error.Code.ShouldBe("raporty.za_duzo_danych");
        zrodlo.Zapytanie!.Fields.ShouldBe(["zl"]);
    }

    [Fact]
    public async Task Okres_odwrocony_lub_za_dlugi_jest_odrzucony()
    {
        DefinicjaRaportu d = new("test", [new("kto")]);
        (await WykonajAsync(d, parametry: new() { ["od"] = "2026-02-01", ["do"] = "2026-01-01" })).Error.Code.ShouldBe("raporty.parametry");
        (await WykonajAsync(d, parametry: new() { ["od"] = "2010-01-01", ["do"] = "2026-01-01" })).Error.Code.ShouldBe("raporty.parametry");
    }

    public static TheoryData<string, DefinicjaRaportu> Niepoprawne => new()
    {
        { "zrodlo", new("nieznane", [new("kto")]) },
        { "kolumny", new("test", []) },
        { "kolumny[0]", new("test", [new("kto; DROP TABLE x")]) },
        { "kolumny[0]", new("test", [new("kto", "suma")]) },
        { "kolumny[0]", new("test", [new("kto", Przedzial: "miesiac")]) },
        { "kolumny[1]", new("test", [new("kto"), new("kto")]) },
        { "kolumny[0]", new("test", [new("kwota")]) }, // kwota bez kolumny waluty
        { "kolumny[0]", new("test", [new("kto", Etykieta: new Dictionary<string, string> { ["pl"] = "<b>" })]) },
        { "filtry[0]", new("test", [new("kto")], [new("kto", "sql", ["x"])]) },
        { "filtry[0]", new("test", [new("kto")], [new("zl", "zawiera", ["1"])]) },
        { "filtry[0]", new("test", [new("kto")], [new("zl", "rowne", ["abc"])]) },
        { "filtry[0]", new("test", [new("kto")], [new("rodzaj", "rowne", ["inny"])]) },
        { "filtry[0]", new("test", [new("kto")], [new("kto", "jedno_z", ["a"], Pytaj: true)]) },
        { "sortowanie", new("test", [new("kto")], Sortowanie: [new(1)]) },
        { "okres", new("test", [new("kto")], Okres: "kiedys") },
    };

    [Theory]
    [MemberData(nameof(Niepoprawne), DisableDiscoveryEnumeration = true)]
    public async Task Niepoprawna_definicja_wskazuje_miejsce_bledu(string miejsce, DefinicjaRaportu definicja)
    {
        var r = await Wykonawca(new Zrodlo()).SprawdzAsync(definicja, _ => true, TestContext.Current.CancellationToken);
        r.Error.Code.ShouldBe("raporty.definicja");
        r.Error.Details!.Keys.ShouldBe([miejsce]);
    }

    [Fact]
    public async Task Zrodlo_bez_uprawnienia_wyglada_jak_nieistniejace() =>
        (await Wykonawca(new Zrodlo()).SprawdzAsync(new DefinicjaRaportu("test", [new("kto")]), _ => false, TestContext.Current.CancellationToken)).Error.Details!.Keys.ShouldBe(["zrodlo"]);

    [Theory]
    [InlineData("biezacy_miesiac", "2026-05-01", "2026-05-31")]
    [InlineData("poprzedni_miesiac", "2026-04-01", "2026-04-30")]
    [InlineData("biezacy_kwartal", "2026-04-01", "2026-06-30")]
    [InlineData("poprzedni_kwartal", "2026-01-01", "2026-03-31")]
    [InlineData("poprzedni_rok", "2025-01-01", "2025-12-31")]
    [InlineData("ostatnie_12_miesiecy", "2025-06-01", "2026-05-31")]
    [InlineData(null, "2026-01-01", "2026-12-31")]
    public void Okresy_domyslne(string? okres, string od, string @do)
    {
        var (a, b) = OkresyRaportu.Zakres(okres, new DateOnly(2026, 5, 20));
        (a, b).ShouldBe((DateOnly.Parse(od, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(@do, System.Globalization.CultureInfo.InvariantCulture)));
    }
}
