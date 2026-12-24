using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 06a: sprawdzenie i plik XML faktury sprzedaży w strukturze FA(3) oraz odczyt faktury zakupu z pliku KSeF.</summary>
public sealed class KsefTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Faktury = "/api/v1/faktury";
    private const string Odczyt = "/api/v1/zakupy/ksef/odczyt";
    private const string NipSprzedawcy = "5260250274";
    private const string NipKlienta = "1234563218";
    private static readonly string[] TypyFv = ["FV"];

    private sealed record Firma(AuthApi Api, string Token, string Podglad, Guid TenantId, Guid Kontrahent);

    private static Task<HttpResponseMessage> GetAsync(AuthApi api, string url, string? token = null) => api.SendAsync(HttpMethod.Get, url, null, token);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private async Task<Firma> FirmaAsync(string nip, string nazwa, string nipKontrahenta, string kontrahentNazwa, bool dostawca)
    {
        var poczatek = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        if (factory.TimeProvider.GetUtcNow() < poczatek)
        {
            factory.TimeProvider.SetUtcNow(poczatek);
        }

        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, nazwa);
        var (_, viewer, _) = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip, nazwaPelna = nazwa, dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = nipKontrahenta, nazwa = kontrahentNazwa, kraj = "PL", dostawca, odbiorca = !dostawca,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, owner), HttpStatusCode.Created));
        return new Firma(api, owner, viewer, tenantId, kontrahent);
    }

    private async Task<Firma> SprzedawcaAsync()
    {
        var s = await FirmaAsync(NipSprzedawcy, "Zażółć Gęślą Jaźń", NipKlienta, "Klient SA", dostawca: false);
        await BodyAsync(await s.Api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, s.Token), HttpStatusCode.Created);
        (await s.Api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874", nazwaBanku = "Bank Testowy", waluta = "PLN", domyslny = true, rachunekVat = false }, s.Token))
            .IsSuccessStatusCode.ShouldBeTrue();
        return s;
    }

    private static async Task<Guid> SzkicAsync(Firma s, string stawka = "23") => Id(await BodyAsync(await s.Api.PostAsync(Faktury, new
    {
        dataWystawienia = "2026-12-20", dataSprzedazy = "2026-12-18", kontrahentId = s.Kontrahent, terminPlatnosci = "2027-01-03",
        pozycje = new object[] { new { nazwa = "Usługa żółta", jednostka = "szt", ilosc = "2", cenaJednostkowa = "617.28", stawkaVat = stawka } },
    }, s.Token), HttpStatusCode.Created));

    private static async Task<byte[]> XmlAsync(HttpResponseMessage r)
    {
        using (r)
        {
            r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            r.Content.Headers.ContentType!.MediaType.ShouldBe("application/xml");
            r.Content.Headers.ContentDisposition!.FileName.ShouldBe("FV-1-2026.xml");
            r.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
            return await r.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        }
    }

    private static async Task<HttpResponseMessage> WyslijAsync(AuthApi api, byte[]? plik, string? token, string? numer = null)
    {
        using var form = new MultipartFormDataContent();
        if (numer is not null)
        {
            form.Add(new StringContent(numer), "numerKsef");
        }

        if (plik is not null)
        {
            var tresc = new ByteArrayContent(plik);
            tresc.Headers.ContentType = new MediaTypeHeaderValue("application/xml");
            form.Add(tresc, "plik", "faktura.xml");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Odczyt, UriKind.Relative)) { Content = form };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Sprzedaz_SprawdzenieIPlik_AkcjeWgStanu()
    {
        var s = await SprzedawcaAsync();
        var id = await SzkicAsync(s);
        var akcje = (await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}", s.Token), HttpStatusCode.OK)).GetProperty("_actions").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!);
        akcje["ksef_sprawdz"].GetProperty("enabled").GetBoolean().ShouldBeTrue();
        akcje["ksef_xml"].GetProperty("enabled").GetBoolean().ShouldBeFalse();

        var szkic = await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/ksef", s.Podglad), HttpStatusCode.OK);
        szkic.GetProperty("gotowa").GetBoolean().ShouldBeTrue();
        szkic.GetProperty("problemy").EnumerateArray().Select(p => p.GetProperty("kod").GetString()).ShouldBe(["szkic"]);
        (await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/ksef/xml", s.Token), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("ksef.szkic");

        await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wystaw", new { }, s.Token), HttpStatusCode.OK);
        var gotowa = await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/ksef", s.Podglad), HttpStatusCode.OK);
        gotowa.GetProperty("struktura").GetString().ShouldBe("FA (3)");
        gotowa.GetProperty("gotowa").GetBoolean().ShouldBeTrue();
        gotowa.GetProperty("problemy").GetArrayLength().ShouldBe(0);
        gotowa.GetProperty("bledyPliku").GetArrayLength().ShouldBe(0);

        var plik = await XmlAsync(await GetAsync(s.Api, $"{Faktury}/{id}/ksef/xml", s.Podglad));
        var pola = XDocument.Parse(Encoding.UTF8.GetString(plik)).Descendants().Where(e => !e.HasElements).ToLookup(e => e.Name.LocalName, e => e.Value);
        pola["P_2"].ShouldBe(["FV/1/2026"]);
        pola["P_15"].ShouldBe(["1518.51"]);
        pola["NIP"].ShouldBe([NipSprzedawcy, NipKlienta]);
        pola["NrRB"].ShouldBe(["PL61109010140000071219812874"]);
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(1));
        (await XmlAsync(await GetAsync(s.Api, $"{Faktury}/{id}/ksef/xml", s.Token))).ShouldBe(plik);
    }

    [Fact]
    public async Task Proforma_NieMaAkcjiKsef()
    {
        var s = await SprzedawcaAsync();
        var id = Id(await BodyAsync(await s.Api.PostAsync($"{Faktury}?typ=PRO", new
        {
            dataWystawienia = "2026-12-20", kontrahentId = s.Kontrahent, pozycje = new object[] { new { nazwa = "Usługa", ilosc = "1", cenaJednostkowa = "10", stawkaVat = "23" } },
        }, s.Token), HttpStatusCode.Created));
        (await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}", s.Token), HttpStatusCode.OK)).GetProperty("_actions").EnumerateArray()
            .ShouldNotContain(a => a.GetProperty("id").GetString()!.StartsWith("ksef", StringComparison.Ordinal));
        (await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/ksef", s.Token), HttpStatusCode.OK)).GetProperty("gotowa").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Zakup_ZPlikuSprzedawcy_DaSieZapisacJakoSzkic()
    {
        var s = await SprzedawcaAsync();
        var id = await SzkicAsync(s);
        await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wystaw", new { }, s.Token), HttpStatusCode.OK);
        var plik = await XmlAsync(await GetAsync(s.Api, $"{Faktury}/{id}/ksef/xml", s.Token));

        var k = await FirmaAsync(NipKlienta, "Klient SA", NipSprzedawcy, "Dostawca", dostawca: true);
        const string BezSumy = "5260250274-20261220-0123456789AB";
        var numer = $"{BezSumy}-{NumerKsef.Suma(BezSumy)}";
        var z = await BodyAsync(await WyslijAsync(k.Api, plik, k.Token, numer), HttpStatusCode.OK);
        z.GetProperty("typ").GetString().ShouldBe("FZ");
        z.GetProperty("bruttoFaktury").GetString().ShouldBe("1518.51");
        z.GetProperty("bledyPliku").GetArrayLength().ShouldBe(0);
        z.GetProperty("uwagi").EnumerateArray().Select(u => u.GetProperty("kod").GetString()).ShouldNotContain("inny_nabywca");
        var dane = z.GetProperty("dane");
        dane.GetProperty("kontrahentId").GetGuid().ShouldBe(k.Kontrahent);
        dane.GetProperty("numerKsef").GetString().ShouldBe(numer);
        dane.GetProperty("numerObcy").GetString().ShouldBe("FV/1/2026");
        dane.GetProperty("pozycje")[0].GetProperty("netto").GetString().ShouldBe("1234.56");

        // Kategorii kosztu nie ma w pliku — wybiera ją użytkownik.
        var zakup = JsonNode.Parse(dane.GetRawText())!;
        zakup["pozycje"]![0]!["kategoria"] = "uslugi_obce";
        var szkic = await BodyAsync(await k.Api.PostAsync("/api/v1/zakupy", zakup, k.Token), HttpStatusCode.Created);
        var zapisany = (await BodyAsync(await GetAsync(k.Api, $"/api/v1/zakupy/{Id(szkic)}", k.Token), HttpStatusCode.OK)).GetProperty("data");
        zapisany.GetProperty("bruttoRazem").GetString().ShouldBe("1518.51");

        // Ten sam plik w firmie, która nie jest nabywcą.
        (await BodyAsync(await WyslijAsync(s.Api, plik, s.Token), HttpStatusCode.OK)).GetProperty("uwagi").EnumerateArray().Select(u => u.GetProperty("kod").GetString()).ShouldContain("inny_nabywca");
    }

    [Fact]
    public async Task Authz_IWalidacja()
    {
        var s = await SprzedawcaAsync();
        var id = await SzkicAsync(s);
        var (_, obcy) = await s.Api.CreateFirmAsync((await s.Api.RegisterAndLoginAsync()).AccessToken, "Inna");
        foreach (var url in new[] { $"{Faktury}/{id}/ksef", $"{Faktury}/{id}/ksef/xml" })
        {
            await BodyAsync(await GetAsync(s.Api, url), HttpStatusCode.Unauthorized);
            await BodyAsync(await GetAsync(s.Api, url, obcy), HttpStatusCode.NotFound);
        }

        var plik = "<a/>"u8.ToArray();
        await BodyAsync(await WyslijAsync(s.Api, plik, null), HttpStatusCode.Unauthorized);
        await BodyAsync(await WyslijAsync(s.Api, plik, s.Podglad), HttpStatusCode.Forbidden);
        foreach (var zly in new[] { plik, "<!DOCTYPE a [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><a>&x;</a>"u8.ToArray(), "%PDF"u8.ToArray() })
        {
            var blad = await BodyAsync(await WyslijAsync(s.Api, zly, s.Token), HttpStatusCode.BadRequest);
            blad.GetProperty("errors").GetProperty("plik").GetArrayLength().ShouldBe(1);
            blad.GetRawText().ShouldNotContain("root:");
        }

        (await BodyAsync(await WyslijAsync(s.Api, plik, s.Token, "zly-numer"), HttpStatusCode.BadRequest)).GetProperty("errors").GetProperty("numerKsef").GetArrayLength().ShouldBe(1);
        await BodyAsync(await WyslijAsync(s.Api, null, s.Token), HttpStatusCode.BadRequest);
        await BodyAsync(await WyslijAsync(s.Api, new byte[(3 * 1024 * 1024) + 1], s.Token), HttpStatusCode.BadRequest);
    }
}
