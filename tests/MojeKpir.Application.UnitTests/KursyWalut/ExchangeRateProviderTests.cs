using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MojeKpir.Application.KursyWalut;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.UnitTests.KursyWalut;

public sealed class ExchangeRateProviderTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    private sealed class StalyCzas(DateTimeOffset teraz) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => teraz;
    }

    private sealed class PamiecStore : IExchangeRateStore
    {
        public List<KursWaluty> Kursy { get; } = [];

        public List<(string Waluta, TabelaKursow Tabela, DateOnly Od, DateOnly Do)> Pokrycia { get; } = [];

        public Task<IReadOnlyList<KursWaluty>> ListAsync(string waluta, TabelaKursow tabela, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<KursWaluty>>([.. Kursy.Where(k => k.Waluta == waluta && k.Tabela == tabela && k.DataObowiazywania >= od && k.DataObowiazywania <= doDnia)]);

        public Task<bool> CoversAsync(string waluta, TabelaKursow tabela, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken) =>
            Task.FromResult(Pokrycia.Any(p => p.Waluta == waluta && p.Tabela == tabela && p.Od <= od && p.Do >= doDnia));

        public Task SaveAsync(IReadOnlyCollection<KursWaluty> kursy, string zrodlo, (string Waluta, TabelaKursow Tabela, DateOnly Od, DateOnly Do)? pokrycie, DateTimeOffset teraz, CancellationToken cancellationToken)
        {
            foreach (var k in kursy.Where(k => !Kursy.Any(x => x.Waluta == k.Waluta && x.Tabela == k.Tabela && x.DataObowiazywania == k.DataObowiazywania)))
            {
                Kursy.Add(k);
            }

            if (pokrycie is { } p)
            {
                Pokrycia.Add(p);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class ProgramowaneZrodlo : IExchangeRateSource
    {
        public List<KursWaluty> Seria { get; } = [];

        public int Wywolania { get; private set; }

        public Error? Blad { get; set; }

        public string Nazwa => "TEST";

        public Task<Result<IReadOnlyList<KursWaluty>>> PobierzSerieAsync(string waluta, TabelaKursow tabela, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken)
        {
            Wywolania++;
            return Task.FromResult(Blad is { } b
                ? Result<IReadOnlyList<KursWaluty>>.Failure(b)
                : Result<IReadOnlyList<KursWaluty>>.Success([.. Seria.Where(k => k.Waluta == waluta && k.Tabela == tabela && k.DataObowiazywania >= od && k.DataObowiazywania <= doDnia)]));
        }
    }

    private static DateOnly D(string s) => DateOnly.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    private static KursWaluty K(string waluta, TabelaKursow tabela, string data, decimal kurs) => new(waluta, tabela, D(data), $"n/{data}", kurs);

    private static (ExchangeRateProvider Provider, PamiecStore Store, ProgramowaneZrodlo Zrodlo) Utworz(DateTimeOffset? teraz = null)
    {
        var store = new PamiecStore();
        var zrodlo = new ProgramowaneZrodlo();
        return (new ExchangeRateProvider(store, zrodlo, new StalyCzas(teraz ?? Teraz), Options.Create(new KursyWalutOptions())), store, zrodlo);
    }

    [Fact]
    public async Task Pierwsze_zapytanie_pobiera_ze_zrodla_zapisuje_kursy_i_pokrycie()
    {
        var (provider, store, zrodlo) = Utworz();
        zrodlo.Seria.AddRange([K("EUR", TabelaKursow.A, "2026-12-03", 4.44m), K("EUR", TabelaKursow.A, "2026-12-04", 4.45m)]);

        var wynik = await provider.OstatniPrzedDniemAsync("eur", D("2026-12-07"), TabelaKursow.A, TestContext.Current.CancellationToken);

        wynik.Value.Kurs.ShouldBe(4.45m);
        wynik.Value.DataObowiazywania.ShouldBe(D("2026-12-04"));
        zrodlo.Wywolania.ShouldBe(1);
        store.Kursy.Count.ShouldBe(2);
        store.Pokrycia.ShouldHaveSingleItem().Do.ShouldBe(D("2026-12-06"));
    }

    [Fact]
    public async Task Drugie_zapytanie_o_zamkniete_okno_nie_wola_zrodla()
    {
        var (provider, _, zrodlo) = Utworz();
        zrodlo.Seria.Add(K("EUR", TabelaKursow.A, "2026-12-04", 4.45m));

        await provider.OstatniPrzedDniemAsync("EUR", D("2026-12-07"), TabelaKursow.A, TestContext.Current.CancellationToken);
        var drugi = await provider.OstatniPrzedDniemAsync("EUR", D("2026-12-07"), TabelaKursow.A, TestContext.Current.CancellationToken);

        drugi.Value.Kurs.ShouldBe(4.45m);
        zrodlo.Wywolania.ShouldBe(1);
    }

    [Fact]
    public async Task Okno_siegajace_dnia_biezacego_nie_jest_zamkniete_i_zawsze_pyta_zrodlo()
    {
        var (provider, store, zrodlo) = Utworz(); // „dziś” = 2026-12-14, okno kończy się 2026-12-14 (dzień − 1 dla zapytania o 15.)
        zrodlo.Seria.Add(K("EUR", TabelaKursow.A, "2026-12-11", 4.40m));

        await provider.OstatniPrzedDniemAsync("EUR", D("2026-12-15"), TabelaKursow.A, TestContext.Current.CancellationToken);
        zrodlo.Seria.Add(K("EUR", TabelaKursow.A, "2026-12-14", 4.41m));
        var drugi = await provider.OstatniPrzedDniemAsync("EUR", D("2026-12-15"), TabelaKursow.A, TestContext.Current.CancellationToken);

        drugi.Value.DataObowiazywania.ShouldBe(D("2026-12-14"));
        zrodlo.Wywolania.ShouldBe(2);
        store.Pokrycia.ShouldBeEmpty();
    }

    [Fact]
    public async Task Bez_tabeli_szuka_w_A_a_potem_w_B()
    {
        var (provider, _, zrodlo) = Utworz();
        zrodlo.Seria.Add(K("VND", TabelaKursow.B, "2026-12-02", 0.00015585m));

        var wynik = await provider.OstatniPrzedDniemAsync("VND", D("2026-12-10"), null, TestContext.Current.CancellationToken);

        wynik.Value.Tabela.ShouldBe(TabelaKursow.B);
        wynik.Value.Kurs.ShouldBe(0.00015585m);
        zrodlo.Wywolania.ShouldBe(2);
    }

    [Fact]
    public async Task Brak_publikacji_w_oknie_to_not_found()
    {
        var (provider, _, _) = Utworz();
        var wynik = await provider.OstatniPrzedDniemAsync("EUR", D("2026-12-10"), TabelaKursow.A, TestContext.Current.CancellationToken);
        wynik.Error.Type.ShouldBe(ErrorType.NotFound);
        wynik.Error.Code.ShouldBe("kursy.brak_kursu");
    }

    [Fact]
    public async Task Awaria_zrodla_jest_propagowana_i_nie_zapisuje_pokrycia()
    {
        var (provider, store, zrodlo) = Utworz();
        zrodlo.Blad = Error.BusinessRule("kursy.zrodlo_niedostepne", "x");
        var wynik = await provider.OstatniPrzedDniemAsync("EUR", D("2026-12-10"), null, TestContext.Current.CancellationToken);
        wynik.Error.Code.ShouldBe("kursy.zrodlo_niedostepne");
        zrodlo.Wywolania.ShouldBe(1);
        store.Pokrycia.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("PLN")]
    [InlineData("EU")]
    [InlineData("12A")]
    [InlineData("")]
    public async Task Niepoprawna_waluta_to_blad_walidacji(string waluta)
    {
        var (provider, _, zrodlo) = Utworz();
        (await provider.OstatniPrzedDniemAsync(waluta, D("2026-12-10"), TabelaKursow.A, TestContext.Current.CancellationToken)).Error.Type.ShouldBe(ErrorType.Validation);
        zrodlo.Wywolania.ShouldBe(0);
    }

    [Fact]
    public async Task Prefetch_zapisuje_serie_i_pokrycie_do_wczoraj_i_toleruje_awarie_pojedynczej_waluty()
    {
        var store = new PamiecStore();
        var zrodlo = new ProgramowaneZrodlo();
        zrodlo.Seria.Add(K("EUR", TabelaKursow.A, "2026-12-11", 4.4m));
        var opcje = new KursyWalutOptions { PrefetchWalutyA = ["eur", "usd"], PrefetchWalutyB = ["VND"] };
        var prefetcher = new KursyWalutPrefetcher(zrodlo, store, new StalyCzas(Teraz), Options.Create(opcje), NullLogger<KursyWalutPrefetcher>.Instance);

        (await prefetcher.PobierzAsync(TestContext.Current.CancellationToken)).ShouldBe(3);
        store.Kursy.ShouldHaveSingleItem();
        store.Pokrycia.Count.ShouldBe(3);
        store.Pokrycia.ShouldAllBe(p => p.Do == D("2026-12-13"));

        zrodlo.Blad = Error.BusinessRule("kursy.zrodlo_niedostepne", "x");
        (await prefetcher.PobierzAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
    }

    [Fact]
    public void Walidator_zapytania_pilnuje_waluty_daty_i_tabeli()
    {
        var walidator = new PobierzKursWalutyValidator(Options.Create(new KursyWalutOptions()), new StalyCzas(Teraz));
        walidator.Validate(new PobierzKursWaluty("EUR", D("2026-12-10"), "A")).IsValid.ShouldBeTrue();
        walidator.Validate(new PobierzKursWaluty("eur", D("2026-12-10"), null)).IsValid.ShouldBeTrue();
        walidator.Validate(new PobierzKursWaluty(null, D("2026-12-10"), null)).IsValid.ShouldBeFalse();
        walidator.Validate(new PobierzKursWaluty("PLN", D("2026-12-10"), null)).IsValid.ShouldBeFalse();
        walidator.Validate(new PobierzKursWaluty("EUR", null, null)).IsValid.ShouldBeFalse();
        walidator.Validate(new PobierzKursWaluty("EUR", D("2001-12-31"), null)).IsValid.ShouldBeFalse();
        walidator.Validate(new PobierzKursWaluty("EUR", D("2027-02-01"), null)).IsValid.ShouldBeFalse();
        walidator.Validate(new PobierzKursWaluty("EUR", D("2026-12-10"), "C")).IsValid.ShouldBeFalse();
    }
}
