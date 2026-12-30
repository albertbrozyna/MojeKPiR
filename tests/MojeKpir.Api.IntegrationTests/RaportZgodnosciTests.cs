using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.RaportZgodnosci;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 25: pakiet dowodowy dla kontroli (ADR-108) — authz, walidacja, zawartość pakietu, manifest z SHA-256 i podpisem HMAC, wykrywanie zmian, izolacja firm.</summary>
public sealed class RaportZgodnosciTests : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/raport-zgodnosci";
    private readonly ApiFactory _factory;

    public RaportZgodnosciTests(ApiFactory factory)
    {
        _factory = factory;
        var start = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);
        if (_factory.TimeProvider.GetUtcNow() < start)
        {
            _factory.TimeProvider.SetUtcNow(start);
        }
    }

    private async Task<(AuthApi Api, string Owner, Guid TenantId, string Viewer, Tokens Login)> SetupAsync()
    {
        var api = new AuthApi(_factory);
        var login = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(login.AccessToken);
        var viewer = await api.AddMemberAsync(_factory, token, tenantId, "Viewer");
        return (api, token, tenantId, viewer.AccessToken, login);
    }

    private async Task RunJobAsync() =>
        await _factory.Services.GetRequiredService<RaportZgodnosciJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);

    private static readonly string[] Audyt = ["audyt"];
    private static readonly string[] AudytISt = ["audyt", "srodki-trwale"];
    private static readonly string[] Nieznana = ["nie-ma-takiej"];
    private static readonly string[] ZlyKod = ["../../x"];
    private static readonly string[] TylkoRaport = ["raport-zgodnosci.generuj", "raport-zgodnosci.przegladaj"];
    private static readonly object Okres = new { od = "2026-01-01", @do = "2026-06-30" };

    private static async Task<Guid> ZlecAsync(AuthApi api, string token, object? body = null)
    {
        using var response = await api.PostAsync(Url, body ?? Okres, token);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    private async Task<Guid> ZlecIWykonajAsync(AuthApi api, string token, object? body = null)
    {
        var id = await ZlecAsync(api, token, body);
        await RunJobAsync();
        var stan = await api.GetJsonAsync($"{Url}/{id}", token);
        stan.GetProperty("status").GetString().ShouldBe("Gotowy", stan.ToString());
        return id;
    }

    private static async Task<byte[]> PobierzAsync(AuthApi api, string token, Guid id)
    {
        using var response = await api.SendAsync(HttpMethod.Get, $"{Url}/{id}/plik", null, token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/zip");
        response.Headers.GetValues("X-Content-SHA256").Single().Length.ShouldBe(64);
        return await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    private static Dictionary<string, byte[]> Rozpakuj(byte[] zip)
    {
        using var archiwum = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return archiwum.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var s = e.Open();
            using var m = new MemoryStream();
            s.CopyTo(m);
            return m.ToArray();
        });
    }

    private static byte[] Spakuj(Dictionary<string, byte[]> pliki)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (nazwa, tresc) in pliki)
            {
                using var s = zip.CreateEntry(nazwa).Open();
                s.Write(tresc);
            }
        }

        return buffer.ToArray();
    }

    private static async Task<JsonElement> WeryfikujPlikAsync(AuthApi api, string token, byte[] zip, HttpStatusCode oczekiwany = HttpStatusCode.OK)
    {
        using var form = new MultipartFormDataContent();
        var plik = new ByteArrayContent(zip);
        plik.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        form.Add(plik, "plik", "pakiet.zip");
        using var response = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/weryfikacja", form, token);
        var tekst = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(oczekiwany, tekst);
        return JsonDocument.Parse(tekst).RootElement.Clone();
    }

    private static async Task DodajSrodekTrwalyAsync(AuthApi api, string token)
    {
        using var response = await api.PostAsync("/api/v1/srodki-trwale", new
        {
            rodzaj = "SrodekTrwaly", numerInwentarzowy = "ST/1", nazwa = "Laptop", symbolKst = "487", dataNabycia = "2026-03-01", dataPrzyjecia = "2026-03-10",
            dataWprowadzenia = "2026-03-15", wartoscPoczatkowa = "12000", dowodNabycia = "FV 1/2026", metoda = "liniowa", stawkaWykazuProc = "30",
        }, token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Authz_brak_tokena_i_zla_rola_na_wszystkich_endpointach()
    {
        var (api, owner, _, viewer, _) = await SetupAsync();
        var id = await ZlecAsync(api, owner);

        foreach (var (method, path) in new[]
        {
            (HttpMethod.Get, Url), (HttpMethod.Get, $"{Url}/sekcje"), (HttpMethod.Get, $"{Url}/{id}"), (HttpMethod.Get, $"{Url}/{id}/plik"), (HttpMethod.Get, $"{Url}/{id}/weryfikacja"),
        })
        {
            (await api.StatusOfAsync(method, path, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, path);
            (await api.StatusOfAsync(method, path, viewer)).ShouldBe(HttpStatusCode.Forbidden, path);
        }

        (await api.StatusOfAsync(HttpMethod.Post, Url, string.Empty, Okres)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, Url, viewer, Okres)).ShouldBe(HttpStatusCode.Forbidden);
        using var form = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "plik", "x.zip" } };
        (await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/weryfikacja", form, null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var form2 = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "plik", "x.zip" } };
        (await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/weryfikacja", form2, viewer)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Audytor_widzi_i_generuje_raport()
    {
        var (api, owner, tenantId, _, _) = await SetupAsync();
        var audytor = await api.AddMemberAsync(_factory, owner, tenantId, "Auditor");
        (await api.StatusOfAsync(HttpMethod.Get, Url, audytor.AccessToken)).ShouldBe(HttpStatusCode.OK);
        var sekcje = await api.GetJsonAsync($"{Url}/sekcje", audytor.AccessToken);
        sekcje.EnumerateArray().Select(s => s.GetProperty("kod").GetString()).ShouldBe(["kpir", "ryczalt", "vat", "jpk", "ksef-faktury", "ksef-upo", "srodki-trwale", "przebieg", "audyt"]);
        sekcje.EnumerateArray().All(s => s.GetProperty("dostepna").GetBoolean()).ShouldBeTrue();
        await ZlecAsync(api, audytor.AccessToken);
    }

    [Fact]
    public async Task Walidacja_okresu_sekcji_i_limitu_zlecen()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        async Task<JsonElement> Bad(object body, string code, HttpStatusCode status = HttpStatusCode.BadRequest)
        {
            using var response = await api.PostAsync(Url, body, owner);
            response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            var json = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
            if (code.Length > 0)
            {
                json.GetProperty("code").GetString().ShouldBe(code);
            }

            return json;
        }

        await Bad(new { od = "2026-06-30", @do = "2026-01-01" }, string.Empty);
        await Bad(new { od = "2020-01-01", @do = "2026-06-30" }, "raport_zgodnosci.okres_za_dlugi");
        await Bad(new { od = "2026-01-01", @do = "2026-06-30", sekcje = Nieznana }, "raport_zgodnosci.sekcja_niedostepna");
        await Bad(new { od = "2026-01-01", @do = "2026-06-30", sekcje = Array.Empty<string>() }, string.Empty);
        await Bad(new { od = "2026-01-01", @do = "2026-06-30", sekcje = ZlyKod }, string.Empty);

        await ZlecAsync(api, owner);
        await ZlecAsync(api, owner);
        var limit = await Bad(Okres, "raport_zgodnosci.limit_zlecen", HttpStatusCode.UnprocessableEntity);
        limit.ValueKind.ShouldBe(JsonValueKind.Object);
    }

    [Fact]
    public async Task Sekcje_sa_ograniczone_uprawnieniami_zlecajacego()
    {
        var (api, owner, tenantId, _, _) = await SetupAsync();
        var czlonek = await api.AddMemberAsync(_factory, owner, tenantId, "Viewer");
        using var create = await api.PostAsync("/api/v1/role", new { nazwa = "Tylko raport zgodności", uprawnienia = TylkoRaport }, owner);
        create.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rola = (await create.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        var viewerRola = await api.RoleIdAsync(owner, "Viewer");
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rola}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{viewerRola}", owner)).ShouldBe(HttpStatusCode.NoContent);

        var sekcje = await api.GetJsonAsync($"{Url}/sekcje", czlonek.AccessToken);
        sekcje.EnumerateArray().Any(s => s.GetProperty("dostepna").GetBoolean()).ShouldBeFalse();
        using var wszystkie = await api.PostAsync(Url, Okres, czlonek.AccessToken);
        wszystkie.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await wszystkie.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("raport_zgodnosci.brak_sekcji");
        using var audyt = await api.PostAsync(Url, new { od = "2026-01-01", @do = "2026-06-30", sekcje = Audyt }, czlonek.AccessToken);
        audyt.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await audyt.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("raport_zgodnosci.sekcja_niedostepna");
    }

    [Fact]
    public async Task Pakiet_zawiera_sekcje_manifest_i_podpis_oraz_przechodzi_weryfikacje()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        await DodajSrodekTrwalyAsync(api, owner);
        var id = await ZlecIWykonajAsync(api, owner);

        var stan = await api.GetJsonAsync($"{Url}/{id}", owner);
        stan.GetProperty("kompletny").GetBoolean().ShouldBeTrue(stan.ToString());
        stan.GetProperty("lancuchAudytuPoprawny").GetBoolean().ShouldBeTrue();
        stan.GetProperty("hashGlowyAudytu").GetString()!.Length.ShouldBe(64);
        stan.GetProperty("sha256").GetString()!.Length.ShouldBe(64);

        var zip = await PobierzAsync(api, owner, id);
        var pliki = Rozpakuj(zip);
        pliki.ShouldContainKey("manifest.json");
        pliki.ShouldContainKey("manifest.sig");
        pliki.ShouldContainKey("audyt/wpisy.ndjson");
        pliki.ShouldContainKey("audyt/weryfikacja-lancucha.json");
        pliki.ShouldContainKey("srodki-trwale/wykaz-srodkow-trwalych.csv");
        Encoding.UTF8.GetString(pliki["srodki-trwale/wykaz-srodkow-trwalych.csv"]).ShouldContain("ST/1");
        Encoding.ASCII.GetString(pliki["manifest.sig"]).Length.ShouldBe(64);

        using var manifest = JsonDocument.Parse(pliki["manifest.json"]);
        manifest.RootElement.GetProperty("raportId").GetGuid().ShouldBe(id);
        manifest.RootElement.GetProperty("strefa").GetString().ShouldBe("UTC");
        var wMa = manifest.RootElement.GetProperty("pliki").EnumerateArray().ToDictionary(p => p.GetProperty("sciezka").GetString()!, p => p.GetProperty("sha256").GetString()!);
        wMa.Keys.OrderBy(k => k, StringComparer.Ordinal).ShouldBe(pliki.Keys.Where(k => !k.StartsWith("manifest.", StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal));
        foreach (var (sciezka, hash) in wMa)
        {
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(pliki[sciezka])).ShouldBe(hash, sciezka);
        }

        var weryfikacjaAudytu = JsonDocument.Parse(pliki["audyt/weryfikacja-lancucha.json"]).RootElement;
        weryfikacjaAudytu.GetProperty("lancuchPoprawny").GetBoolean().ShouldBeTrue();
        weryfikacjaAudytu.GetProperty("hashGlowy").GetString().ShouldBe(stan.GetProperty("hashGlowyAudytu").GetString());
        Encoding.UTF8.GetString(pliki["audyt/wpisy.ndjson"]).ShouldContain("\"hash\"");

        var zapisany = await api.GetJsonAsync($"{Url}/{id}/weryfikacja", owner);
        zapisany.GetProperty("poprawny").GetBoolean().ShouldBeTrue(zapisany.ToString());
        (await WeryfikujPlikAsync(api, owner, zip)).GetProperty("poprawny").GetBoolean().ShouldBeTrue();

        var audyty = await api.GetJsonAsync("/api/v1/audyt?akcja=PobierzPlikRaportuZgodnosci", owner);
        audyty.GetProperty("items").GetArrayLength().ShouldBeGreaterThan(0);
        var wygenerowano = await api.GetJsonAsync("/api/v1/audyt?akcja=raport-zgodnosci.wygenerowano", owner);
        wygenerowano.GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Zmiana_pliku_manifestu_podpisu_albo_dodanie_pliku_jest_wykrywane()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var id = await ZlecIWykonajAsync(api, owner, new { od = "2026-01-01", @do = "2026-06-30", sekcje = AudytISt });
        var oryginal = Rozpakuj(await PobierzAsync(api, owner, id));

        var zmienionyPlik = new Dictionary<string, byte[]>(oryginal) { ["audyt/wpisy.ndjson"] = [.. oryginal["audyt/wpisy.ndjson"], .. "{}\n"u8.ToArray()] };
        var w1 = await WeryfikujPlikAsync(api, owner, Spakuj(zmienionyPlik));
        w1.GetProperty("poprawny").GetBoolean().ShouldBeFalse();
        w1.GetProperty("podpisPoprawny").GetBoolean().ShouldBeTrue();
        w1.GetProperty("problemy").EnumerateArray().Select(p => p.GetProperty("kod").GetString()).ShouldContain("raport_zgodnosci.weryfikacja.zmieniony_plik");

        var zmienionyManifest = new Dictionary<string, byte[]>(oryginal) { ["manifest.json"] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(oryginal["manifest.json"]).Replace("\"kompletny\": true", "\"kompletny\": false", StringComparison.Ordinal)) };
        var w2 = await WeryfikujPlikAsync(api, owner, Spakuj(zmienionyManifest));
        w2.GetProperty("poprawny").GetBoolean().ShouldBeFalse();
        w2.GetProperty("podpisPoprawny").GetBoolean().ShouldBeFalse();

        var zlyPodpis = new Dictionary<string, byte[]>(oryginal) { ["manifest.sig"] = Encoding.ASCII.GetBytes(new string('0', 64)) };
        (await WeryfikujPlikAsync(api, owner, Spakuj(zlyPodpis))).GetProperty("podpisPoprawny").GetBoolean().ShouldBeFalse();

        var nadmiar = new Dictionary<string, byte[]>(oryginal) { ["audyt/podrzucony.txt"] = "x"u8.ToArray() };
        (await WeryfikujPlikAsync(api, owner, Spakuj(nadmiar))).GetProperty("problemy").EnumerateArray().Select(p => p.GetProperty("kod").GetString())
            .ShouldContain("raport_zgodnosci.weryfikacja.plik_spoza_manifestu");

        // Nie-ZIP i pakiet innej firmy nie są pakietem tej firmy.
        using var smiec = await ApiPostFileAsync(api, owner, "to nie jest zip"u8.ToArray());
        smiec.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var obcy = new AuthApi(_factory);
        var obcyLogin = await obcy.RegisterAndLoginAsync();
        var (_, obcyToken) = await obcy.CreateFirmAsync(obcyLogin.AccessToken, "Obca firma");
        using var cudzy = await ApiPostFileAsync(obcy, obcyToken, Spakuj(oryginal));
        cudzy.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await cudzy.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("raport_zgodnosci.nieznany_pakiet");
    }

    private static async Task<HttpResponseMessage> ApiPostFileAsync(AuthApi api, string token, byte[] zawartosc)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(zawartosc), "plik", "pakiet.zip" } };
        return await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/weryfikacja", form, token);
    }

    [Fact]
    public async Task Weryfikacja_bez_pliku_to_400_a_obca_firma_nie_widzi_raportu()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var id = await ZlecIWykonajAsync(api, owner, new { od = "2026-01-01", @do = "2026-01-31", sekcje = Audyt });
        using var bezPliku = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/weryfikacja", new MultipartFormDataContent { { new StringContent("x"), "pole" } }, owner);
        bezPliku.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var obcy = new AuthApi(_factory);
        var obcyLogin = await obcy.RegisterAndLoginAsync();
        var (_, obcyToken) = await obcy.CreateFirmAsync(obcyLogin.AccessToken, "Obca");
        foreach (var sciezka in new[] { $"{Url}/{id}", $"{Url}/{id}/plik", $"{Url}/{id}/weryfikacja" })
        {
            (await obcy.StatusOfAsync(HttpMethod.Get, sciezka, obcyToken)).ShouldBe(HttpStatusCode.NotFound, sciezka);
        }

        (await obcy.GetJsonAsync(Url, obcyToken)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Zlecenie_i_pobranie_pakietu_wymagaja_swiezego_step_up()
    {
        var (api, owner, tenantId, _, login) = await SetupAsync();
        var id = await ZlecIWykonajAsync(api, owner, new { od = "2026-01-01", @do = "2026-01-31", sekcje = Audyt });
        _factory.TimeProvider.Advance(TimeSpan.FromMinutes(11));
        using var refresh = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken });
        var token = await api.SwitchAsync((await AuthApi.ReadTokensAsync(refresh)).AccessToken, tenantId);

        foreach (var (method, path, body) in new (HttpMethod, string, object?)[] { (HttpMethod.Post, Url, Okres), (HttpMethod.Get, $"{Url}/{id}/plik", null) })
        {
            using var odmowa = await api.SendAsync(method, path, body, token);
            odmowa.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await odmowa.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("auth.step_up_wymagany");
        }

        (await api.StatusOfAsync(HttpMethod.Get, Url, token)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/weryfikacja", token)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Wygasniecie_usuwa_plik_ale_kopia_pakietu_nadal_da_sie_zweryfikowac()
    {
        var (api, owner, tenantId, _, login) = await SetupAsync();
        var id = await ZlecIWykonajAsync(api, owner, new { od = "2026-01-01", @do = "2026-01-31", sekcje = Audyt });
        var zip = await PobierzAsync(api, owner, id);

        _factory.TimeProvider.Advance(TimeSpan.FromHours(80));
        await RunJobAsync();
        using var refresh = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken });
        owner = await api.SwitchAsync((await AuthApi.ReadTokensAsync(refresh)).AccessToken, tenantId);
        (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("status").GetString().ShouldBe("Wygasl");
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/weryfikacja", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await WeryfikujPlikAsync(api, owner, zip)).GetProperty("poprawny").GetBoolean().ShouldBeTrue();
    }
}
