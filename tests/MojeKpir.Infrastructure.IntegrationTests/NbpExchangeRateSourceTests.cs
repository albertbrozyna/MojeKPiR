using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MojeKpir.Application.KursyWalut;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Infrastructure.KursyWalut;

namespace MojeKpir.Infrastructure.IntegrationTests;

/// <summary>Adapter NBP i odporność (timeout, ponowienia, bezpiecznik) na sztucznym <see cref="HttpMessageHandler"/> — zero ruchu sieciowego; fixtury zbudowane w kodzie (kształt jak w NBP Web API).</summary>
public sealed class NbpExchangeRateSourceTests
{
    private static string SeriaJson(string tabela = "A", string kod = "EUR", params (string No, string Data, string Mid)[] kursy) =>
        $$"""{"table":"{{tabela}}","currency":"x","code":"{{kod}}","rates":[{{string.Join(",", kursy.Select(k => $$"""{"no":"{{k.No}}","effectiveDate":"{{k.Data}}","mid":{{k.Mid}}}"""))}}]}""";

    private static HttpResponseMessage Json(string json, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class Skrypt(params Func<HttpRequestMessage, Task<HttpResponseMessage>>[] odpowiedzi) : HttpMessageHandler
    {
        private int _i;

        public List<Uri> Zadania { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Zadania.Add(request.RequestUri!);
            var odpowiedz = odpowiedzi[Math.Min(_i++, odpowiedzi.Length - 1)];
            return odpowiedz(request);
        }
    }

    private static Func<HttpRequestMessage, Task<HttpResponseMessage>> Odp(HttpResponseMessage r) => _ => Task.FromResult(r);

    private static Func<HttpRequestMessage, Task<HttpResponseMessage>> Odp(Func<HttpResponseMessage> f) => _ => Task.FromResult(f());

    private static Func<HttpRequestMessage, Task<HttpResponseMessage>> Blad() => _ => throw new HttpRequestException("siec");

    private sealed class Czas : TimeProvider
    {
        public DateTimeOffset Teraz { get; set; } = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Teraz;
    }

    private static (NbpExchangeRateSource Zrodlo, Skrypt Skrypt, CircuitBreakerState Bezpiecznik, Czas Czas, List<TimeSpan> Opoznienia) Zloz(KursyWalutOptions? opcje = null, params Func<HttpRequestMessage, Task<HttpResponseMessage>>[] odpowiedzi)
    {
        opcje ??= new KursyWalutOptions { OpoznieniePonowieniaMs = 10, MaksPonowien = 2, BezpiecznikProgBledow = 3, BezpiecznikPrzerwaSekundy = 30, TimeoutSeconds = 1 };
        var czas = new Czas();
        var bezpiecznik = new CircuitBreakerState(czas);
        var skrypt = new Skrypt(odpowiedzi);
        var opoznienia = new List<TimeSpan>();
        var handler = new NbpResilienceHandler(Options.Create(opcje), bezpiecznik, NullLogger<NbpResilienceHandler>.Instance, (d, _) =>
        {
            opoznienia.Add(d);
            return Task.CompletedTask;
        })
        { InnerHandler = skrypt };
        var http = new HttpClient(handler) { BaseAddress = new Uri(opcje.BaseUrl) };
        return (new NbpExchangeRateSource(http, NullLogger<NbpExchangeRateSource>.Instance), skrypt, bezpiecznik, czas, opoznienia);
    }

    private static readonly DateOnly Od = new(2026, 12, 1);
    private static readonly DateOnly Do = new(2026, 12, 10);

    [Fact]
    public async Task Parsuje_serie_i_buduje_poprawny_adres_bez_klucza_api()
    {
        var (zrodlo, skrypt, _, _, _) = Zloz(null, Odp(Json(SeriaJson("A", "EUR", ("233/A/NBP/2026", "2026-12-01", "4.4522"), ("234/A/NBP/2026", "2026-12-02", "4.4320")))));

        var wynik = await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken);

        wynik.Value.Count.ShouldBe(2);
        wynik.Value[0].ShouldBe(new KursWaluty("EUR", TabelaKursow.A, new DateOnly(2026, 12, 1), "233/A/NBP/2026", 4.4522m));
        skrypt.Zadania.ShouldHaveSingleItem().ToString().ShouldBe("https://api.nbp.pl/api/exchangerates/rates/a/eur/2026-12-01/2026-12-10/?format=json");
    }

    [Fact]
    public async Task Zachowuje_dokladnosc_osmiu_miejsc_tabeli_B()
    {
        var (zrodlo, _, _, _, _) = Zloz(null, Odp(Json(SeriaJson("B", "VND", ("048/B/NBP/2026", "2026-12-02", "0.00015585")))));
        (await zrodlo.PobierzSerieAsync("VND", TabelaKursow.B, Od, Do, TestContext.Current.CancellationToken)).Value.Single().Kurs.ShouldBe(0.00015585m);
    }

    [Fact]
    public async Task Http_404_to_pusta_seria_bez_ponowien()
    {
        var (zrodlo, skrypt, _, _, _) = Zloz(null, Odp(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("404 NotFound - Brak danych") }));
        (await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken)).Value.ShouldBeEmpty();
        skrypt.Zadania.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Http_400_to_blad_walidacji_bez_ponowien()
    {
        var (zrodlo, skrypt, _, _, _) = Zloz(null, Odp(new HttpResponseMessage(HttpStatusCode.BadRequest)));
        (await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken)).Error.Code.ShouldBe("kursy.zakres_niepoprawny");
        skrypt.Zadania.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("{ nie json")]
    [InlineData("""{"table":"B","code":"EUR","rates":[]}""")]
    [InlineData("""{"table":"A","code":"USD","rates":[]}""")]
    [InlineData("""{"table":"A","code":"EUR","rates":[{"no":"1","effectiveDate":"2026-12-01","mid":-1}]}""")]
    [InlineData("""{"table":"A","code":"EUR","rates":[{"no":"1","effectiveDate":"nie-data","mid":1}]}""")]
    [InlineData("""{"table":"A","code":"EUR"}""")]
    public async Task Niepoprawna_odpowiedz_to_zrodlo_niedostepne(string tresc)
    {
        var (zrodlo, _, _, _, _) = Zloz(null, Odp(Json(tresc)));
        (await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken)).Error.Code.ShouldBe("kursy.zrodlo_niedostepne");
    }

    [Fact]
    public async Task Ponawia_po_5xx_z_narastajacym_opoznieniem_i_zwraca_wynik()
    {
        var (zrodlo, skrypt, _, _, opoznienia) = Zloz(
            null,
            Odp(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)), Blad(), Odp(Json(SeriaJson("A", "EUR", ("1/A/NBP/2026", "2026-12-01", "4.4")))));

        (await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken)).Value.Count.ShouldBe(1);
        skrypt.Zadania.Count.ShouldBe(3);
        opoznienia.ShouldBe([TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(20)]);
    }

    [Fact]
    public async Task Po_wyczerpaniu_ponowien_zwraca_zrodlo_niedostepne()
    {
        var (zrodlo, skrypt, _, _, _) = Zloz(null, Odp(() => new HttpResponseMessage(HttpStatusCode.BadGateway)));
        (await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken)).Error.Code.ShouldBe("kursy.zrodlo_niedostepne");
        skrypt.Zadania.Count.ShouldBe(3);
    }

    private sealed class WisiPierwszy : HttpMessageHandler
    {
        public int Proby { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (++Proby == 1)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return Json(SeriaJson("A", "EUR", ("1/A/NBP/2026", "2026-12-01", "4.4")));
        }
    }

    [Fact]
    public async Task Timeout_pojedynczej_proby_jest_ponawiany()
    {
        var opcje = new KursyWalutOptions { OpoznieniePonowieniaMs = 1, MaksPonowien = 1, TimeoutSeconds = 1 };
        var inner = new WisiPierwszy();
        var handler = new NbpResilienceHandler(Options.Create(opcje), new CircuitBreakerState(TimeProvider.System), NullLogger<NbpResilienceHandler>.Instance, (_, _) => Task.CompletedTask) { InnerHandler = inner };
        var zrodlo = new NbpExchangeRateSource(new HttpClient(handler) { BaseAddress = new Uri(opcje.BaseUrl) }, NullLogger<NbpExchangeRateSource>.Instance);

        (await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken)).Value.Count.ShouldBe(1);
        inner.Proby.ShouldBe(2);
    }

    [Fact]
    public async Task Bezpiecznik_otwiera_obwod_po_serii_bledow_i_zamyka_po_przerwie()
    {
        var (zrodlo, skrypt, bezpiecznik, czas, _) = Zloz(
            new KursyWalutOptions { OpoznieniePonowieniaMs = 1, MaksPonowien = 0, BezpiecznikProgBledow = 2, BezpiecznikPrzerwaSekundy = 30, TimeoutSeconds = 1 },
            Odp(() => new HttpResponseMessage(HttpStatusCode.InternalServerError)), Odp(() => new HttpResponseMessage(HttpStatusCode.InternalServerError)),
            Odp(Json(SeriaJson("A", "EUR", ("1/A/NBP/2026", "2026-12-01", "4.4")))));

        (await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        bezpiecznik.IsOpen.ShouldBeFalse();
        (await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        bezpiecznik.IsOpen.ShouldBeTrue();

        // Obwód otwarty: żądanie nie dociera do źródła.
        var zadanBefore = skrypt.Zadania.Count;
        (await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken)).Error.Code.ShouldBe("kursy.zrodlo_niedostepne");
        skrypt.Zadania.Count.ShouldBe(zadanBefore);

        // Po przerwie próba testowa przechodzi i zamyka obwód.
        czas.Teraz = czas.Teraz.AddSeconds(31);
        (await zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        bezpiecznik.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public async Task Anulowanie_przez_wywolujacego_nie_jest_bledem_zrodla()
    {
        var (zrodlo, _, _, _, _) = Zloz(null, Odp(Json(SeriaJson())));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => zrodlo.PobierzSerieAsync("EUR", TabelaKursow.A, Od, Do, cts.Token));
    }
}
