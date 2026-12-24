using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using MojeKpir.Application.Kontrahenci.Weryfikacje;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Infrastructure.Kontrahenci.Weryfikacje;
using MojeKpir.Infrastructure.KursyWalut;

namespace MojeKpir.Infrastructure.IntegrationTests;

/// <summary>Klienci wykazu VAT i VIES na sztucznym <see cref="HttpMessageHandler"/>; kształt odpowiedzi wg specyfikacji (ADR-095). NIP-y są testowe.</summary>
public sealed class KlienciRejestrowTests
{
    private const string NipTestowy = "5260250274";
    private const string Nrb = "61109010140000071219812874";
    private static readonly DateOnly Dzien = new(2026, 12, 24);

    private sealed class Skrypt(params Func<HttpResponseMessage>[] odpowiedzi) : HttpMessageHandler
    {
        public List<(HttpMethod Metoda, Uri Adres, string? Tresc, bool BezSladu)> Zadania { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Zadania.Add((request.Method, request.RequestUri!, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken), OdpornoscUslugi.BezSladu(request)));
            return odpowiedzi[Math.Min(Zadania.Count - 1, odpowiedzi.Length - 1)]();
        }
    }

    private static Func<HttpResponseMessage> Json(string json, HttpStatusCode kod = HttpStatusCode.OK) => () => new(kod) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (HttpClient Http, Skrypt Skrypt) Zloz(UslugaOptions opcje, params Func<HttpResponseMessage>[] odpowiedzi)
    {
        var skrypt = new Skrypt(odpowiedzi);
        var odpornosc = new OdpornoscUslugi(opcje, new CircuitBreakerState(TimeProvider.System), (_, _) => Task.CompletedTask) { InnerHandler = skrypt };
        return (new HttpClient(odpornosc) { BaseAddress = WeryfikacjeInfrastructureExtensions.Adres(opcje.BaseUrl) }, skrypt);
    }

    private static (BialaListaVatClient Klient, Skrypt Skrypt) Wykaz(params Func<HttpResponseMessage>[] odpowiedzi)
    {
        var (http, skrypt) = Zloz(new BialaListaOptions(), odpowiedzi);
        return (new BialaListaVatClient(http, NullLogger<BialaListaVatClient>.Instance), skrypt);
    }

    private static string Status(string kod) =>
        $$$$"""{"result":{"subject":{"nip":"{{{{NipTestowy}}}}","status":"x","statusCode":"{{{{kod}}}}","requestId":"abc-1","responseDateTime":"24-12-2026 10:00:00"}}}""";

    [Theory]
    [InlineData("C", StatusWykazu.Czynny)]
    [InlineData("Z", StatusWykazu.Zwolniony)]
    [InlineData("N", StatusWykazu.Niezarejestrowany)]
    [InlineData("B", StatusWykazu.NieFiguruje)]
    public async Task Status_podmiotu(string kod, string oczekiwany)
    {
        var (klient, skrypt) = Wykaz(Json(Status(kod)));
        var wynik = await klient.SprawdzNipAsync(NipTestowy, Dzien, TestContext.Current.CancellationToken);
        wynik.Value.ShouldBe(new StatusWykazu(oczekiwany, "abc-1", "24-12-2026 10:00:00"));
        var zadanie = skrypt.Zadania.ShouldHaveSingleItem();
        zadanie.Adres.ShouldBe(new Uri($"https://wykazpodatnikowvat.mf.gov.pl/api2/status/nip/{NipTestowy}?date=2026-12-24"));
        zadanie.BezSladu.ShouldBeTrue();
    }

    [Theory]
    [InlineData("X", "weryfikacja.niedostepna")]
    [InlineData("?", "weryfikacja.niedostepna")]
    [InlineData("I", "weryfikacja.odrzucona")]
    [InlineData("D", "weryfikacja.odrzucona")]
    public async Task Kod_bez_informacji_o_podmiocie_nie_jest_wynikiem(string kod, string blad) =>
        (await Wykaz(Json(Status(kod))).Klient.SprawdzNipAsync(NipTestowy, Dzien, TestContext.Current.CancellationToken)).Error.Code.ShouldBe(blad);

    [Theory]
    [InlineData("TAK", true)]
    [InlineData("NIE", false)]
    public async Task Rachunek(string odpowiedz, bool przypisany)
    {
        var (klient, skrypt) = Wykaz(Json($$$"""{"result":{"accountAssigned":"{{{odpowiedz}}}","requestDateTime":"24-12-2026 10:00:00","requestId":"r-1"}}"""));
        (await klient.SprawdzRachunekAsync(NipTestowy, Nrb, Dzien, TestContext.Current.CancellationToken)).Value.ShouldBe(new RachunekWykazu(przypisany, "r-1", "24-12-2026 10:00:00"));
        skrypt.Zadania[0].Adres.AbsolutePath.ShouldBe($"/api/check/nip/{NipTestowy}/bank-account/{Nrb}");
    }

    /// <summary>Awaria, strona ochrony ruchu zamiast danych i nieznany kształt nigdy nie znaczą „nie ma w wykazie”.</summary>
    [Theory]
    [InlineData("<html>Request unsuccessful</html>", 200)]
    [InlineData("{}", 200)]
    [InlineData("""{"result":{"accountAssigned":"MOZE"}}""", 200)]
    [InlineData("""{"result":null}""", 200)]
    [InlineData("", 503)]
    [InlineData("", 404)]
    [InlineData("", 302)]
    public async Task Nieczytelna_odpowiedz_to_brak_odpowiedzi(string tresc, int kod) =>
        (await Wykaz(Json(tresc, (HttpStatusCode)kod)).Klient.SprawdzRachunekAsync(NipTestowy, Nrb, Dzien, TestContext.Current.CancellationToken)).Error.ShouldBe(WeryfikacjeBledy.Niedostepna);

    [Fact]
    public async Task Limit_i_odrzucenie_bez_ponowien_a_blad_serwera_z_ponowieniem()
    {
        var ct = TestContext.Current.CancellationToken;
        var (limit, l) = Wykaz(Json("", HttpStatusCode.TooManyRequests));
        (await limit.SprawdzNipAsync(NipTestowy, Dzien, ct)).Error.ShouldBe(WeryfikacjeBledy.Limit);
        l.Zadania.Count.ShouldBe(1);

        var (zle, z) = Wykaz(Json("""{"message":"x","code":"WL-101"}""", HttpStatusCode.BadRequest));
        (await zle.SprawdzNipAsync(NipTestowy, Dzien, ct)).Error.ShouldBe(WeryfikacjeBledy.Odrzucona);
        z.Zadania.Count.ShouldBe(1);

        var (chwilowy, c) = Wykaz(Json("", HttpStatusCode.ServiceUnavailable), Json(Status("C")));
        (await chwilowy.SprawdzNipAsync(NipTestowy, Dzien, ct)).IsSuccess.ShouldBeTrue();
        c.Zadania.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Bezpiecznik_przestaje_pytac()
    {
        var (http, skrypt) = Zloz(new BialaListaOptions { MaksPonowien = 0, BezpiecznikProgBledow = 2 }, () => throw new HttpRequestException("siec"));
        var klient = new BialaListaVatClient(http, NullLogger<BialaListaVatClient>.Instance);
        for (var i = 0; i < 5; i++)
        {
            (await klient.SprawdzNipAsync(NipTestowy, Dzien, TestContext.Current.CancellationToken)).Error.ShouldBe(WeryfikacjeBledy.Niedostepna);
        }

        skrypt.Zadania.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Dane_podmiotu_i_podmiot_nieznaleziony()
    {
        var ct = TestContext.Current.CancellationToken;
        var (jest, _) = Wykaz(Json($$$"""{"result":{"subject":{"name":"Firma","nip":"{{{NipTestowy}}}","statusVat":"Czynny","regon":"123456785","residenceAddress":null,"workingAddress":"ul. A 1","representatives":[{"pesel":"x"}]},"requestId":"s-1","requestDateTime":"d"}}"""));
        (await jest.PobierzDanePodmiotuAsync(NipTestowy, Dzien, ct)).Value.ShouldBe(new PodmiotWykazu(true, "Firma", "Czynny", "123456785", "ul. A 1", "s-1", "d"));
        (await Wykaz(Json("""{"result":{"subject":null,"requestId":"s-2","requestDateTime":"d"}}""")).Klient.PobierzDanePodmiotuAsync(NipTestowy, Dzien, ct)).Value.Znaleziony.ShouldBeFalse();
        (await Wykaz(Json("""{"result":{"subject":null}}""")).Klient.PobierzDanePodmiotuAsync(NipTestowy, Dzien, ct)).Error.ShouldBe(WeryfikacjeBledy.Niedostepna);
    }

    private static (ViesClient Klient, Skrypt Skrypt) Vies(string json)
    {
        var (http, skrypt) = Zloz(new ViesOptions(), Json(json));
        return (new ViesClient(http, NullLogger<ViesClient>.Instance), skrypt);
    }

    [Fact]
    public async Task Vies_wynik_i_identyfikator_tylko_z_numerem_pytajacego()
    {
        var ct = TestContext.Current.CancellationToken;
        var numer = NumerVatUe.Create("PL" + NipTestowy).Value;
        var (klient, skrypt) = Vies("""{"countryCode":"PL","vatNumber":"5260250274","requestDate":"2026-12-24T10:00:00Z","valid":true,"requestIdentifier":"","name":"---","address":"---"}""");
        (await klient.SprawdzNumerAsync(numer, null, ct)).Value.ShouldBe(new NumerVies(true, null, null, null, "2026-12-24T10:00:00Z"));
        skrypt.Zadania[0].Adres.ShouldBe(new Uri("https://ec.europa.eu/taxation_customs/vies/rest-api/check-vat-number"));
        skrypt.Zadania[0].Tresc!.ShouldContain("\"vatNumber\":\"5260250274\"");

        var (zPytajacym, s2) = Vies("""{"valid":false,"requestIdentifier":"WAPI-1","requestDate":"d"}""");
        (await zPytajacym.SprawdzNumerAsync(numer, numer, ct)).Value.ShouldBe(new NumerVies(false, null, null, "WAPI-1", "d"));
        s2.Zadania[0].Tresc!.ShouldContain("\"requesterMemberStateCode\":\"PL\"");
    }

    [Theory]
    [InlineData("""{"actionSucceed":false,"errorWrappers":[{"error":"MS_UNAVAILABLE"}]}""", "weryfikacja.niedostepna")]
    [InlineData("""{"actionSucceed":false,"errorWrappers":[{"error":"IP_BLOCKED"}]}""", "weryfikacja.niedostepna")]
    [InlineData("""{"actionSucceed":false,"errorWrappers":[{"error":"INVALID_INPUT"}]}""", "weryfikacja.odrzucona")]
    [InlineData("""{"actionSucceed":false,"errorWrappers":[]}""", "weryfikacja.niedostepna")]
    [InlineData("{}", "weryfikacja.niedostepna")]
    public async Task Vies_blad_z_kodem_200_to_nie_numer_niewazny(string json, string blad) =>
        (await Vies(json).Klient.SprawdzNumerAsync(NumerVatUe.Create("PL" + NipTestowy).Value, null, TestContext.Current.CancellationToken)).Error.Code.ShouldBe(blad);

    [Theory]
    [InlineData("http://example.com/")]
    [InlineData("ftp://example.com/")]
    [InlineData("https://ktos:haslo@example.com/")]
    [InlineData("api")]
    public void Adres_uslugi_musi_byc_bezpieczny(string adres) => Should.Throw<InvalidOperationException>(() => WeryfikacjeInfrastructureExtensions.Adres(adres));
}
