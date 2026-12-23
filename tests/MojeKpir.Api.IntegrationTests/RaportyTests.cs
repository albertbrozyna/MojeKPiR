using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class RaportyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/raporty";
    private const string Kod = "kontrahenci.lista";
    private static readonly string[] TylkoRaporty = ["raporty.odczyt"];

    private async Task<(AuthApi Api, string Owner, string Viewer, string Auditor, string Other, Guid TenantId)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var auditor = await api.AddMemberAsync(factory, token, tenantId, "Auditor");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, viewer.AccessToken, auditor.AccessToken, otherToken, tenantId);
    }

    private static async Task<HttpResponseMessage> PostAsync(AuthApi api, string path, string? bearer, object? body = null) =>
        await api.PostAsync(path, body ?? new { }, bearer);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static async Task<Guid> KontrahentAsync(AuthApi api, string token, string nazwa, object? pola = null)
    {
        using var r = await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci",
            rodzajIdentyfikatora = "brak",
            nazwa,
            kraj = "PL",
            dostawca = true,
            odbiorca = false,
            polaWlasne = pola,
        }, token);
        return (await JsonAsync(r, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private static string[] Nazwy(JsonElement wynik) =>
        [.. wynik.GetProperty("wiersze").EnumerateArray().Select(w => w[0].GetString()!)];

    [Fact]
    public async Task Authz_katalog_wykonanie_i_eksport()
    {
        var (api, owner, viewer, auditor, _, tenantId) = await SetupAsync();

        foreach (var (method, path) in new[] { (HttpMethod.Get, Url), (HttpMethod.Post, $"{Url}/{Kod}/wykonaj"), (HttpMethod.Post, $"{Url}/{Kod}/eksport?format=csv") })
        {
            (await api.StatusOfAsync(method, path, string.Empty, method == HttpMethod.Post ? new { } : null)).ShouldBe(HttpStatusCode.Unauthorized, path);
        }

        // Viewer przegląda, ale nie eksportuje; Auditor eksportuje; Owner wszystko.
        (await api.StatusOfAsync(HttpMethod.Get, Url, viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{Kod}/wykonaj", viewer, new { })).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{Kod}/eksport?format=csv", viewer, new { })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{Kod}/eksport?format=csv", auditor, new { })).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{Kod}/eksport?format=xlsx", owner, new { })).ShouldBe(HttpStatusCode.OK);

        // Członek bez uprawnień nie ma dostępu do niczego.
        var bez = await api.AddMemberWithoutPermissionsAsync(factory, owner, tenantId);
        (await api.StatusOfAsync(HttpMethod.Get, Url, bez.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{Kod}/wykonaj", bez.AccessToken, new { })).ShouldBe(HttpStatusCode.Forbidden);

        // raporty.odczyt bez uprawnienia specyficznego raportu: raport niewidoczny w katalogu i nieuruchamialny (404).
        var czlonek = await api.AddMemberWithoutPermissionsAsync(factory, owner, tenantId);
        using var rola = await api.PostAsync("/api/v1/role", new { nazwa = "Tylko raporty " + Guid.CreateVersion7(), uprawnienia = TylkoRaporty }, owner);
        var rolaId = (await JsonAsync(rola, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rolaId}", owner)).ShouldBe(HttpStatusCode.NoContent);
        var katalog = await api.GetJsonAsync(Url, czlonek.AccessToken);
        katalog.GetProperty("raporty").EnumerateArray().ShouldBeEmpty();
        katalog.GetProperty("formatyEksportu").EnumerateArray().ShouldBeEmpty();
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{Kod}/wykonaj", czlonek.AccessToken, new { })).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Katalog_zawiera_metadane_parametrow_i_formaty()
    {
        var (api, owner, viewer, _, _, _) = await SetupAsync();
        var katalog = await api.GetJsonAsync(Url, owner);
        var raport = katalog.GetProperty("raporty").EnumerateArray().Single(r => r.GetProperty("kod").GetString() == Kod);
        raport.GetProperty("nazwa").GetString().ShouldBe("Lista kontrahentów");
        var parametry = raport.GetProperty("parametry").EnumerateArray().ToDictionary(p => p.GetProperty("nazwa").GetString()!);
        parametry["oznaczenie"].GetProperty("typ").GetString().ShouldBe("choice");
        parametry["oznaczenie"].GetProperty("opcje").GetArrayLength().ShouldBe(2);
        parametry["zarchiwizowani"].GetProperty("typ").GetString().ShouldBe("bool");
        katalog.GetProperty("formatyEksportu").EnumerateArray().Select(f => f.GetString()).ShouldBe(["csv", "pdf", "xlsx"]);
        (await api.GetJsonAsync(Url, viewer)).GetProperty("formatyEksportu").EnumerateArray().ShouldBeEmpty();
    }

    [Fact]
    public async Task Walidacja_parametrow_kodu_i_formatu()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var wykonaj = $"{Url}/{Kod}/wykonaj";

        (await api.StatusOfAsync(HttpMethod.Post, wykonaj, owner, new { parametry = new Dictionary<string, string> { ["nieznany"] = "1" } })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, wykonaj, owner, new { parametry = new Dictionary<string, string> { ["oznaczenie"] = "klient" } })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, wykonaj, owner, new { parametry = new Dictionary<string, string> { ["zarchiwizowani"] = "moze" } })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, wykonaj, owner, new { parametry = new Dictionary<string, string> { ["fraza"] = "a" } })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, wykonaj, owner, new { parametry = new Dictionary<string, string> { ["kraj"] = "POL" } })).ShouldBe(HttpStatusCode.BadRequest);
        using (var zle = await api.PostAsync(wykonaj, new { parametry = new Dictionary<string, string> { ["oznaczenie"] = "klient" } }, owner))
        {
            var problem = await JsonAsync(zle, HttpStatusCode.BadRequest);
            problem.GetProperty("code").GetString().ShouldBe("raporty.parametry");
        }

        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/nie.ma.takiego/wykonaj", owner, new { })).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/Zly_Kod/wykonaj", owner, new { })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{Kod}/eksport?format=docx", owner, new { })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{Kod}/eksport", owner, new { })).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Happy_path_pola_wlasne_zalaczniki_filtry_i_izolacja_tenantow()
    {
        var (api, owner, viewer, _, other, _) = await SetupAsync();
        using (var def = await api.PostAsync("/api/v1/pola-wlasne/definicje", new { typEncji = "kontrahent", klucz = "klasa", etykieta = "Klasa klienta", typ = "text" }, owner))
        {
            def.StatusCode.ShouldBe(HttpStatusCode.Created, await def.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        var alfa = await KontrahentAsync(api, owner, "Alfa Sp. z o.o.", new { klasa = "VIP" });
        await KontrahentAsync(api, owner, "Beta");
        await KontrahentAsync(api, other, "Cudzy Kontrahent");
        await ZalacznikiTestData.UploadAsync(api, owner, alfa, ZalacznikiTestData.Pdf());
        await ZalacznikiTestData.UploadAsync(api, owner, alfa, ZalacznikiTestData.Pdf(seed: 9), "druga.pdf");

        using var response = await api.PostAsync($"{Url}/{Kod}/wykonaj", new { }, owner);
        var wynik = await JsonAsync(response, HttpStatusCode.OK);
        Nazwy(wynik).ShouldBe(["Alfa Sp. z o.o.", "Beta"]);
        wynik.GetProperty("obcieto").GetBoolean().ShouldBeFalse();
        var kolumny = wynik.GetProperty("kolumny").EnumerateArray().Select(k => k.GetProperty("klucz").GetString()!).ToList();
        kolumny.ShouldContain("pole.klasa");
        kolumny.ShouldContain("zalaczniki");
        var alfaWiersz = wynik.GetProperty("wiersze").EnumerateArray().First();
        alfaWiersz[kolumny.IndexOf("pole.klasa")].GetString().ShouldBe("VIP");
        alfaWiersz[kolumny.IndexOf("zalaczniki")].GetInt32().ShouldBe(2);
        wynik.GetProperty("wiersze")[1][kolumny.IndexOf("zalaczniki")].GetInt32().ShouldBe(0);

        // Filtry parametrów (fraza) i obcy tenant widzi wyłącznie własne dane.
        using var filtr = await api.PostAsync($"{Url}/{Kod}/wykonaj", new { parametry = new Dictionary<string, string> { ["fraza"] = "bet" } }, owner);
        Nazwy(await JsonAsync(filtr, HttpStatusCode.OK)).ShouldBe(["Beta"]);
        using var cudzy = await api.PostAsync($"{Url}/{Kod}/wykonaj", new { }, other);
        Nazwy(await JsonAsync(cudzy, HttpStatusCode.OK)).ShouldBe(["Cudzy Kontrahent"]);

        // Viewer widzi kontrahentów i ma uprawnienie do załączników (kolumna jest), ale pola własne bez zmian.
        using var zViewera = await api.PostAsync($"{Url}/{Kod}/wykonaj", new { }, viewer);
        Nazwy(await JsonAsync(zViewera, HttpStatusCode.OK)).ShouldBe(["Alfa Sp. z o.o.", "Beta"]);
    }

    [Fact]
    public async Task Eksport_csv_i_xlsx_pliki_nazwy_naglowki_i_audyt()
    {
        var (api, owner, _, _, other, _) = await SetupAsync();
        await KontrahentAsync(api, owner, "=HYPERLINK(\"http://zlosliwy\")");
        await KontrahentAsync(api, owner, "Zwykły");

        using var csv = await api.PostAsync($"{Url}/{Kod}/eksport?format=csv", new { }, owner);
        csv.StatusCode.ShouldBe(HttpStatusCode.OK);
        csv.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        csv.Content.Headers.ContentDisposition!.FileNameStar.ShouldStartWith(Kod);
        csv.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        var bytes = await csv.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        bytes[..3].ShouldBe([0xEF, 0xBB, 0xBF]);
        var tekst = Encoding.UTF8.GetString(bytes[3..]);
        tekst.ShouldStartWith("Nazwa;");
        tekst.ShouldContain("\"'=HYPERLINK(");
        tekst.ShouldContain("Zwykły");

        using var xlsx = await api.PostAsync($"{Url}/{Kod}/eksport?format=XLSX", new { }, owner);
        xlsx.StatusCode.ShouldBe(HttpStatusCode.OK);
        xlsx.Content.Headers.ContentType!.MediaType.ShouldBe("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        using var ms = new MemoryStream(await xlsx.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        zip.GetEntry("xl/worksheets/sheet1.xml").ShouldNotBeNull();
        using var arkusz = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var xml = await arkusz.ReadToEndAsync(TestContext.Current.CancellationToken);
        xml.ShouldContain("Zwykły");
        xml.ShouldNotContain("<f>");

        using var pdf = await api.PostAsync($"{Url}/{Kod}/eksport?format=pdf", new { }, owner);
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        using var dokument = UglyToad.PdfPig.PdfDocument.Open(await pdf.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        string.Concat(dokument.GetPages().Select(s => s.Text)).ShouldContain("=HYPERLINK(");

        // Eksport trafia do audytu (komenda: akcja + zasób raport/kod); audyt obcego tenanta go nie widzi.
        var wpisy = (await api.GetJsonAsync("/api/v1/audyt?akcja=EksportujRaport", owner)).GetProperty("items").EnumerateArray().ToList();
        wpisy.Count.ShouldBe(3);
        wpisy.ShouldAllBe(w => w.GetProperty("resourceType").GetString() == "raport" && w.GetProperty("resourceId").GetString() == Kod);
        (await api.GetJsonAsync("/api/v1/audyt?akcja=EksportujRaport", other)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public void Rejestr_raportow_jest_wypelniany_skanem_i_ma_unikalne_kody()
    {
        using var scope = factory.Services.CreateScope();
        var katalog = scope.ServiceProvider.GetRequiredService<MojeKpir.Application.Raporty.ReportCatalog>();
        katalog.All.Select(r => r.Code).ShouldContain(Kod);
        katalog.All.Select(r => r.Code).Distinct().Count().ShouldBe(katalog.All.Count);
    }
}
