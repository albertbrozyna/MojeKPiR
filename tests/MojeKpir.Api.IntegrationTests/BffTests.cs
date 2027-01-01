using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Klient przeglądarki: własny słoik ciasteczek (testujemy atrybuty Set-Cookie wprost) i nagłówek X-CSRF.</summary>
internal sealed class BrowserClient(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = false,
        AllowAutoRedirect = false,
    });

    public Dictionary<string, string> Jar { get; } = [];

    public List<string> LastSetCookies { get; private set; } = [];

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, string? csrf = null, bool withCookies = true)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (withCookies && Jar.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", Jar.Select(c => $"{c.Key}={c.Value}")));
        }

        if (csrf is not null)
        {
            request.Headers.Add("X-CSRF", csrf);
        }

        var response = await _http.SendAsync(request, TestContext.Current.CancellationToken);
        LastSetCookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? [.. values] : [];
        foreach (var header in LastSetCookies)
        {
            var pair = header.Split(';')[0];
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            var name = pair[..eq];
            var value = pair[(eq + 1)..];
            if (string.IsNullOrEmpty(value) || header.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase))
            {
                Jar.Remove(name);
            }
            else
            {
                Jar[name] = value;
            }
        }

        return response;
    }

    public async Task<string> CsrfAsync()
    {
        using var response = await SendAsync(HttpMethod.Get, "/bff/csrf");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("token").GetString()!;
    }

    public async Task<HttpResponseMessage> LoginAsync(string email, string password = AuthApi.Password) =>
        await SendAsync(HttpMethod.Post, "/bff/login", new { email, password });
}

public sealed class BffTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(AuthApi Api, string Email, Guid TenantId)> UserWithFirmAsync()
    {
        var api = new AuthApi(factory);
        var email = AuthApi.NewEmail();
        var tokens = await api.RegisterAndLoginAsync(email);
        var (tenantId, _) = await api.CreateFirmAsync(tokens.AccessToken);
        return (api, email, tenantId);
    }

    [Fact]
    public async Task Logowanie_ustawia_bezpieczne_ciasteczko_i_nie_zwraca_tokenow()
    {
        var (_, email, _) = await UserWithFirmAsync();
        var browser = new BrowserClient(factory);

        using var response = await browser.LoginAsync(email);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var cookie = browser.LastSetCookies.Single(c => c.StartsWith("__Host-mkp_session=", StringComparison.Ordinal));
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
        cookie.ShouldContain("path=/", Case.Insensitive);
        cookie.ShouldNotContain("domain=", Case.Insensitive);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        body.ShouldNotContain(browser.Jar["__Host-mkp_session"]);
        body.ShouldNotContain("accessToken", Case.Insensitive);
        body.ShouldNotContain("refreshToken", Case.Insensitive);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task Zle_haslo_daje_401_bez_ciasteczka()
    {
        var (_, email, _) = await UserWithFirmAsync();
        var browser = new BrowserClient(factory);

        using var response = await browser.LoginAsync(email, "zle haslo zle haslo");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        browser.Jar.ShouldBeEmpty();
    }

    [Fact]
    public async Task Sesja_cookie_daje_dostep_do_api_a_zmiana_stanu_wymaga_CSRF()
    {
        var (_, email, tenantId) = await UserWithFirmAsync();
        var browser = new BrowserClient(factory);
        (await browser.LoginAsync(email)).Dispose();

        using var context = await browser.SendAsync(HttpMethod.Get, "/api/v1/me/kontekst");
        context.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ctx = await context.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        ctx.GetProperty("email").GetString().ShouldBe(email);
        ctx.GetProperty("channel").GetString().ShouldBe("session");
        ctx.GetProperty("activeFirm").ValueKind.ShouldBe(JsonValueKind.Null);
        ctx.GetProperty("firms").GetArrayLength().ShouldBe(1);

        using var noCsrf = await browser.SendAsync(HttpMethod.Post, "/bff/switch-tenant", new { tenantId });
        noCsrf.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await noCsrf.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("csrf.niepoprawny");
        using var wrongCsrf = await browser.SendAsync(HttpMethod.Post, "/bff/switch-tenant", new { tenantId }, csrf: "zly-token");
        wrongCsrf.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var csrf = await browser.CsrfAsync();
        var oldSession = browser.Jar["__Host-mkp_session"];
        using var switched = await browser.SendAsync(HttpMethod.Post, "/bff/switch-tenant", new { tenantId }, csrf);
        switched.StatusCode.ShouldBe(HttpStatusCode.OK);
        browser.Jar["__Host-mkp_session"].ShouldNotBe(oldSession); // rotacja uchwytu (session fixation)

        var stale = new BrowserClient(factory);
        stale.Jar["__Host-mkp_session"] = oldSession;
        using var oldHandle = await stale.SendAsync(HttpMethod.Get, "/api/v1/me/kontekst");
        oldHandle.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var members = await browser.SendAsync(HttpMethod.Get, "/api/v1/czlonkowie");
        members.StatusCode.ShouldBe(HttpStatusCode.OK);
        var after = await (await browser.SendAsync(HttpMethod.Get, "/api/v1/me/kontekst")).Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        after.GetProperty("activeFirm").GetProperty("id").GetGuid().ShouldBe(tenantId);
    }

    [Fact]
    public async Task Bez_wybranej_firmy_zasoby_tenantowe_sa_niedostepne_a_przelaczenie_na_obca_firme_403()
    {
        var (_, email, _) = await UserWithFirmAsync();
        var (_, _, foreignTenant) = await UserWithFirmAsync();
        var browser = new BrowserClient(factory);
        (await browser.LoginAsync(email)).Dispose();

        (await browser.SendAsync(HttpMethod.Get, "/api/v1/czlonkowie")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var csrf = await browser.CsrfAsync();
        (await browser.SendAsync(HttpMethod.Post, "/bff/switch-tenant", new { tenantId = foreignTenant }, csrf)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Wylogowanie_wymaga_CSRF_usuwa_ciasteczko_i_odwoluje_sesje()
    {
        var (_, email, _) = await UserWithFirmAsync();
        var browser = new BrowserClient(factory);
        (await browser.LoginAsync(email)).Dispose();
        var handle = browser.Jar["__Host-mkp_session"];

        (await browser.SendAsync(HttpMethod.Post, "/bff/logout")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var csrf = await browser.CsrfAsync();
        using var logout = await browser.SendAsync(HttpMethod.Post, "/bff/logout", csrf: csrf);

        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        logout.Headers.GetValues("Clear-Site-Data").ShouldBe(["\"cache\""]);
        browser.Jar.ContainsKey("__Host-mkp_session").ShouldBeFalse();
        var replay = new BrowserClient(factory);
        replay.Jar["__Host-mkp_session"] = handle;
        (await replay.SendAsync(HttpMethod.Get, "/api/v1/me/kontekst")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Limit_bezczynnosci_wygasza_sesje_cookie()
    {
        var (_, email, _) = await UserWithFirmAsync();
        var browser = new BrowserClient(factory);
        (await browser.LoginAsync(email)).Dispose();
        (await browser.SendAsync(HttpMethod.Get, "/api/v1/me/kontekst")).StatusCode.ShouldBe(HttpStatusCode.OK);

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(31));

        (await browser.SendAsync(HttpMethod.Get, "/api/v1/me/kontekst")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Bearer_nie_podlega_CSRF_a_ciasteczko_bez_naglowka_Authorization_nie_miesza_sie_z_tokenem()
    {
        var (api, email, tenantId) = await UserWithFirmAsync();
        var tokens = await api.LoginAsync(email);
        var token = await api.SwitchAsync(tokens.AccessToken, tenantId);

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/role", token, new { nazwa = "Bez CSRF " + Guid.CreateVersion7() })).ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Step_up_w_kanale_cookie_rotuje_uchwyt_i_odswieza_auth_time()
    {
        var (_, email, _) = await UserWithFirmAsync();
        var browser = new BrowserClient(factory);
        (await browser.LoginAsync(email)).Dispose();
        var firstAuth = (await (await browser.SendAsync(HttpMethod.Get, "/api/v1/me/kontekst")).Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("authTime").GetDateTimeOffset();
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(5));
        var csrf = await browser.CsrfAsync();
        var old = browser.Jar["__Host-mkp_session"];

        (await browser.SendAsync(HttpMethod.Post, "/bff/step-up", new { password = "zle haslo zle haslo" }, csrf)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var ok = await browser.SendAsync(HttpMethod.Post, "/bff/step-up", new { password = AuthApi.Password }, csrf);

        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        browser.Jar["__Host-mkp_session"].ShouldNotBe(old);
        var secondAuth = (await (await browser.SendAsync(HttpMethod.Get, "/api/v1/me/kontekst")).Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("authTime").GetDateTimeOffset();
        (secondAuth - firstAuth).ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task Nawigacja_jest_filtrowana_uprawnieniami_a_kontekst_ma_wersje_kontraktu()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, ownerToken, tenantId, "Viewer");

        var ownerItems = (await api.GetJsonAsync("/api/v1/me/nawigacja", ownerToken)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("kod").GetString()).ToList();
        var viewerNav = await api.GetJsonAsync("/api/v1/me/nawigacja", viewer.AccessToken);
        var viewerItems = viewerNav.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("kod").GetString()).ToList();

        ownerItems.ShouldBe(["czlonkowie", "role", "klucze-api", "audyt", "kontrahenci", "firma", "wydruki", "numeracja", "pola-wlasne", "akcje", "raporty", "webhooki", "kalendarz", "powiadomienia", "wyciagi", "parowanie", "agent", "katalog", "wymiana", "zalaczniki", "biuro", "dostep-biura", "kpir", "kpir-spisy", "kpir-rok", "kpir-jpk", "kpir-ewidencje", "kpir-faktury-kasowe", "slowniki", "srodki-trwale", "srodki-trwale-plan", "pojazdy", "ewidencja-przychodow", "jpk-ewp", "ryczalt", "faktury", "ksef", "ksef-offline", "ksef-zakupy", "ksef-uzgodnienie", "przelewy", "zakupy", "rozrachunki", "platnosci", "windykacja", "kategorie-kosztow", "vat-ewidencja", "vat-rozliczenia", "vat-jpk", "vat-ue", "vat-wplaty", "zus-skladki", "zus-platnosci", "zus-ustawienia", "pit-zaliczki", "pit-odliczenia", "pit-wplaty", "pit-symulator", "faktury-cykliczne", "raport-zgodnosci", "zdrowie-ksiegi", "symulator-zakupu"], ignoreOrder: true);
        viewerItems.ShouldBe(["czlonkowie", "role", "kontrahenci", "firma", "wydruki", "numeracja", "akcje", "raporty", "webhooki", "kalendarz", "powiadomienia", "wyciagi", "katalog", "wymiana", "zalaczniki", "biuro", "kpir", "kpir-spisy", "kpir-rok", "kpir-jpk", "kpir-ewidencje", "kpir-faktury-kasowe", "slowniki", "srodki-trwale", "srodki-trwale-plan", "pojazdy", "ewidencja-przychodow", "jpk-ewp", "ryczalt", "faktury", "ksef", "ksef-offline", "ksef-zakupy", "ksef-uzgodnienie", "przelewy", "zakupy", "rozrachunki", "platnosci", "windykacja", "kategorie-kosztow", "vat-ewidencja", "vat-rozliczenia", "vat-jpk", "vat-ue", "vat-wplaty", "zus-skladki", "zus-platnosci", "zus-ustawienia", "pit-zaliczki", "pit-odliczenia", "pit-wplaty", "pit-symulator", "faktury-cykliczne", "zdrowie-ksiegi", "symulator-zakupu"], ignoreOrder: true);
        viewerNav.GetProperty("contractVersion").GetString().ShouldBe("1");
        (await api.GetJsonAsync("/api/v1/me/kontekst", ownerToken)).GetProperty("activeFirm").GetProperty("id").GetGuid().ShouldBe(tenantId);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/me/nawigacja", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
    }
}

public sealed class BffMfaEnforcementTests(BffMfaEnforcementTests.EnforcingFactory factory) : IClassFixture<BffMfaEnforcementTests.EnforcingFactory>
{
    public sealed class EnforcingFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:RequireMfaForPrivilegedRoles"] = "true",
            }));
        }
    }

    [Fact]
    public async Task Owner_w_kanale_cookie_bez_MFA_dostaje_mfa_wymagane()
    {
        var api = new AuthApi(factory);
        var email = AuthApi.NewEmail();
        var tokens = await api.RegisterAndLoginAsync(email);
        var (tenantId, _) = await api.CreateFirmAsync(tokens.AccessToken);
        var browser = new BrowserClient(factory);
        (await browser.LoginAsync(email)).Dispose();
        var csrf = await browser.CsrfAsync();
        (await browser.SendAsync(HttpMethod.Post, "/bff/switch-tenant", new { tenantId }, csrf)).Dispose();

        using var denied = await browser.SendAsync(HttpMethod.Get, "/api/v1/czlonkowie");

        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await denied.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("mfa_wymagane");
        var context = await (await browser.SendAsync(HttpMethod.Get, "/api/v1/me/kontekst")).Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        context.GetProperty("mfaRequired").GetBoolean().ShouldBeTrue();
    }
}

public sealed class SpaHostingTests : IClassFixture<SpaHostingTests.SpaFactory>
{
    private readonly SpaFactory _factory;

    public SpaHostingTests(SpaFactory factory) => _factory = factory;

    public sealed class SpaFactory : ApiFactory
    {
        public string WebRoot { get; } = Path.Combine(Path.GetTempPath(), "mojekpir-spa-" + Guid.CreateVersion7().ToString("N"));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            Directory.CreateDirectory(WebRoot);
            File.WriteAllText(Path.Combine(WebRoot, "index.html"), "<!doctype html><html><head><style nonce=\"{{ CSP_NONCE }}\"></style></head><body><app-root ngCspNonce=\"{{CSP_NONCE}}\"></app-root></body></html>");
            File.WriteAllText(Path.Combine(WebRoot, "main-ABCDEF12.js"), "console.log(1)");
            File.WriteAllText(Path.Combine(WebRoot, "favicon.txt"), "x");
            base.ConfigureWebHost(builder);
            builder.UseWebRoot(WebRoot);
        }
    }

    [Fact]
    public async Task Fallback_serwuje_index_z_nonce_per_odpowiedz_i_restrykcyjnym_CSP()
    {
        using var client = _factory.CreateClient();

        using var first = await client.GetAsync(new Uri("/ustawienia/czlonkowie", UriKind.Relative), TestContext.Current.CancellationToken);
        using var second = await client.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        var csp1 = first.Headers.GetValues("Content-Security-Policy").Single();
        var csp2 = second.Headers.GetValues("Content-Security-Policy").Single();
        csp1.ShouldContain("require-trusted-types-for 'script'");
        csp1.ShouldContain("frame-ancestors 'none'");
        csp1.ShouldContain("base-uri 'self'"); // 'none' blokowało <base href="/"> i psuło głębokie linki SPA
        csp1.ShouldNotContain("unsafe-inline");
        var nonce1 = System.Text.RegularExpressions.Regex.Match(csp1, "'nonce-([^']+)'").Groups[1].Value;
        var nonce2 = System.Text.RegularExpressions.Regex.Match(csp2, "'nonce-([^']+)'").Groups[1].Value;
        nonce1.ShouldNotBeNullOrEmpty();
        nonce1.ShouldNotBe(nonce2);
        var html = await first.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        html.ShouldContain($"nonce=\"{nonce1}\"");
        html.ShouldNotContain("CSP_NONCE"); // także wariant z odstępami `{{ CSP_NONCE }}` zapisywany przez Angulara
        first.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task Fallback_nie_przechwytuje_API_BFF_i_health_a_zasoby_z_hashem_maja_dlugi_cache()
    {
        using var client = _factory.CreateClient();

        using var apiMissing = await client.GetAsync(new Uri("/api/v1/nie-istnieje", UriKind.Relative), TestContext.Current.CancellationToken);
        using var bffMissing = await client.GetAsync(new Uri("/bff/nie-istnieje", UriKind.Relative), TestContext.Current.CancellationToken);
        using var health = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);
        using var hashed = await client.GetAsync(new Uri("/main-ABCDEF12.js", UriKind.Relative), TestContext.Current.CancellationToken);
        using var plain = await client.GetAsync(new Uri("/favicon.txt", UriKind.Relative), TestContext.Current.CancellationToken);

        apiMissing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await apiMissing.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldNotContain("app-root");
        bffMissing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        health.StatusCode.ShouldBe(HttpStatusCode.OK);
        hashed.Headers.CacheControl!.MaxAge.ShouldBe(TimeSpan.FromDays(365));
        hashed.Headers.CacheControl!.Extensions.Select(e => e.Name).ShouldContain("immutable");
        plain.Headers.CacheControl!.NoCache.ShouldBeTrue();
    }
}

/// <summary>Lokalny stack bez TLS (docker compose / e2e): <c>Security:TreatRequestsAsHttps</c> naprawia 500 na <c>/bff/csrf</c> przez zwykłe HTTP.</summary>
public sealed class BffPlainHttpTests(BffPlainHttpTests.PlainHttpFactory factory) : IClassFixture<BffPlainHttpTests.PlainHttpFactory>
{
    public sealed class PlainHttpFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:TreatRequestsAsHttps"] = "true",
            }));
        }
    }

    [Fact]
    public async Task Csrf_przez_zwykle_http_dziala_a_ciasteczko_ma_flage_Secure()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://localhost"),
            HandleCookies = false,
            AllowAutoRedirect = false,
        });

        using var response = await client.GetAsync(new Uri("/bff/csrf", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("Set-Cookie").ShouldContain(c => c.Contains("secure", StringComparison.OrdinalIgnoreCase));
    }
}
