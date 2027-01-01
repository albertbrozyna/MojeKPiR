using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Spoofing / Elevation (THREAT-MODEL, uwierzytelnianie): podrobione i niepoprawne tokeny oraz manifest endpointów.</summary>
public sealed class AuthenticationSecurityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>Endpointy anonimowe z uzasadnieniem — każdy inny endpoint <c>api/v1</c> musi wymagać uwierzytelnienia.</summary>
    private static readonly Dictionary<string, string> AnonymousWhitelist = new(StringComparer.Ordinal)
    {
        ["api/v{version:apiVersion}/auth/register"] = "rejestracja konta przed uwierzytelnieniem",
        ["api/v{version:apiVersion}/auth/confirm-email"] = "potwierdzenie e-maila tokenem jednorazowym",
        ["api/v{version:apiVersion}/auth/resend-confirmation"] = "ponowienie potwierdzenia (anty-enumeracja)",
        ["api/v{version:apiVersion}/auth/login"] = "logowanie",
        ["api/v{version:apiVersion}/auth/refresh"] = "odświeżenie tokenem nieprzezroczystym (access mógł wygasnąć)",
        ["api/v{version:apiVersion}/auth/forgot-password"] = "reset hasła (anty-enumeracja)",
        ["api/v{version:apiVersion}/auth/reset-password"] = "reset hasła tokenem jednorazowym",
        ["api/v{version:apiVersion}/auth/login/mfa"] = "drugi etap logowania tokenem pośrednim MFA",
        ["api/v{version:apiVersion}/tlumaczenia/jezyki"] = "lista języków katalogu tłumaczeń (dane publiczne, potrzebne ekranowi logowania; ADR-064)",
        ["api/v{version:apiVersion}/tlumaczenia/{jezyk}"] = "katalog tłumaczeń rdzenia i pluginów (dane publiczne); nadpisania firmy tylko dla członka (ADR-064)",
    };

    /// <summary>Endpointy „tylko zalogowany” (bez uprawnienia modułu) z uzasadnieniem — każdy inny chroniony endpoint musi mieć <c>RequirePermission</c>.</summary>
    private static readonly Dictionary<string, string> AuthenticatedOnlyWhitelist = new(StringComparer.Ordinal)
    {
        ["api/v{version:apiVersion}/auth/logout"] = "wylogowanie bieżącej sesji",
        ["api/v{version:apiVersion}/account"] = "dane własnego konta",
        ["api/v{version:apiVersion}/account/change-password"] = "operacja na własnym koncie",
        ["api/v{version:apiVersion}/account/change-email"] = "operacja na własnym koncie",
        ["api/v{version:apiVersion}/account/confirm-email-change"] = "operacja na własnym koncie",
        ["api/v{version:apiVersion}/account/sessions"] = "własne sesje",
        ["api/v{version:apiVersion}/account/sessions/{id:guid}"] = "własne sesje",
        ["api/v{version:apiVersion}/account/sessions/revoke-all"] = "własne sesje",
        ["api/v{version:apiVersion}/firmy"] = "utworzenie firmy — dostępne każdemu zalogowanemu (limit na konto)",
        ["api/v{version:apiVersion}/me/firmy"] = "własne członkostwa",
        ["api/v{version:apiVersion}/rodo/moje-dane"] = "eksport danych własnego konta (RODO), step-up",
        ["api/v{version:apiVersion}/rodo/konto/anonimizuj"] = "anonimizacja własnego konta (RODO), step-up",
        ["api/v{version:apiVersion}/tlumaczenia/ustawienia"] = "własne ustawienia języka (konto i firma bieżącego kontekstu)",
        ["api/v{version:apiVersion}/tlumaczenia/ustawienia/uzytkownik"] = "preferencja języka własnego konta",
        ["api/v{version:apiVersion}/wyglad"] = "wygląd interfejsu własnego konta i domyślna paleta bieżącej firmy",
        ["api/v{version:apiVersion}/auth/switch-tenant"] = "wybór kontekstu firmy, weryfikowany członkostwem",
        ["api/v{version:apiVersion}/czlonkowie/opusc"] = "opuszczenie firmy przez własne członkostwo",
        ["api/v{version:apiVersion}/me/zaproszenia/{token}/akceptuj"] = "akceptacja własnego zaproszenia (e-mail + token)",
        ["api/v{version:apiVersion}/me/zaproszenia/{token}/odrzuc"] = "odrzucenie własnego zaproszenia",
        ["api/v{version:apiVersion}/biuro"] = "tworzenie/lista własnych biur (POST/GET) — dostęp wynika z członkostwa w biurze (RLS), nie z firmy",
        ["api/v{version:apiVersion}/me/zaproszenia-biura/{token}/akceptuj"] = "akceptacja własnego zaproszenia do biura (e-mail + token, MFA)",
        ["api/v{version:apiVersion}/me/uprawnienia"] = "własne uprawnienia w bieżącej firmie",
        ["api/v{version:apiVersion}/auth/step-up"] = "ponowne potwierdzenie tożsamości własnej sesji",
        ["api/v{version:apiVersion}/me/kontekst"] = "kontekst UI własnej sesji (firmy, menu przefiltrowane uprawnieniami)",
        ["api/v{version:apiVersion}/me/pulpit"] = "pulpit własnej sesji, karty przefiltrowane uprawnieniami",
        ["api/v{version:apiVersion}/me/nawigacja"] = "menu własnej sesji przefiltrowane uprawnieniami",
        ["api/v{version:apiVersion}/account/mfa"] = "własna konfiguracja MFA (GET status, DELETE wyłączenie ze step-up)",
        ["api/v{version:apiVersion}/account/mfa/setup"] = "własna konfiguracja MFA",
        ["api/v{version:apiVersion}/account/mfa/confirm"] = "własna konfiguracja MFA",
        ["api/v{version:apiVersion}/account/mfa/recovery-codes"] = "własne kody odzyskiwania (step-up)",
    };

    /// <summary>Sekret w ścieżce trafia do logów pośredników i historii; istniejące trasy zaproszeń maskuje <c>MaskowanieSciezek</c>.</summary>
    [Fact]
    public void Zadna_nowa_trasa_nie_przyjmuje_sekretu_w_sciezce()
    {
        string[] sekrety = ["token", "sekret", "haslo", "secret", "password"];
        var trasy = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.Parameters.Any(p => sekrety.Any(x => p.Name.Contains(x, StringComparison.OrdinalIgnoreCase))))
            .Select(e => e.RoutePattern.RawText!.TrimStart('/')).Order(StringComparer.Ordinal).ToList();

        trasy.ShouldBe(
        [
            "api/v{version:apiVersion}/me/zaproszenia-biura/{token}/akceptuj",
            "api/v{version:apiVersion}/me/zaproszenia/{token}/akceptuj",
            "api/v{version:apiVersion}/me/zaproszenia/{token}/odrzuc",
        ]);
    }

    [Fact]
    public void Manifest_kazdy_chroniony_endpoint_ma_uprawnienie_albo_jest_na_liscie_tylko_zalogowany()
    {
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.TrimStart('/').StartsWith("api/v", StringComparison.Ordinal) == true)
            .ToList();

        foreach (var endpoint in endpoints.Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null))
        {
            var pattern = endpoint.RoutePattern.RawText!.TrimStart('/');
            var hasPermission = endpoint.Metadata.GetMetadata<MojeKpir.Api.Tenancy.RequirePermissionMetadata>() is not null
                || endpoint.Metadata.GetMetadata<MojeKpir.Api.Tenancy.RequireInstanceAdminMetadata>() is not null;
            (hasPermission ^ AuthenticatedOnlyWhitelist.ContainsKey(pattern))
                .ShouldBeTrue($"{pattern}: albo RequirePermission, albo wpis w AuthenticatedOnlyWhitelist (nie oba)");
        }

        // Lista nie może zawierać nieistniejących endpointów.
        AuthenticatedOnlyWhitelist.Keys.Except(endpoints.Select(e => e.RoutePattern.RawText!.TrimStart('/'))).ShouldBeEmpty();
    }

    [Fact]
    public void Manifest_kazdy_endpoint_api_jest_anonimowy_tylko_z_uzasadnieniem()
    {
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.TrimStart('/').StartsWith("api/v", StringComparison.Ordinal) == true)
            .ToList();

        endpoints.ShouldNotBeEmpty();
        foreach (var endpoint in endpoints)
        {
            var pattern = endpoint.RoutePattern.RawText!.TrimStart('/');
            var anonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            var requiresAuth = endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null;
            (anonymous ^ requiresAuth).ShouldBeTrue($"{pattern}: endpoint musi jawnie wybrać AllowAnonymous albo RequireAuthorization");
            if (anonymous)
            {
                AnonymousWhitelist.ShouldContainKey(pattern, $"{pattern} jest anonimowy bez wpisu w manifeście");
            }
        }

        endpoints.Where(e => e.RoutePattern.RawText!.Contains("/account", StringComparison.Ordinal))
            .ShouldAllBe(e => e.Metadata.GetMetadata<IAuthorizeData>() != null && e.Metadata.GetMetadata<IAllowAnonymous>() == null);
        endpoints.Select(e => e.RoutePattern.RawText!.TrimStart('/')).ShouldContain("api/v{version:apiVersion}/auth/logout");
    }

    /// <summary>Endpointy BFF: anonimowe tylko logowanie i pobranie tokenu CSRF; reszta wymaga sesji.</summary>
    [Fact]
    public void Manifest_BFF_tylko_login_i_csrf_sa_anonimowe()
    {
        var bff = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.TrimStart('/').StartsWith("bff/", StringComparison.Ordinal))
            .ToDictionary(e => e.RoutePattern.RawText!.TrimStart('/'), e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null);

        bff.Keys.ShouldBe(["bff/csrf", "bff/login", "bff/login/mfa", "bff/step-up", "bff/switch-tenant", "bff/logout", "bff/biuro/{biuroId:guid}/klienci/{tenantId:guid}/przelacz"], ignoreOrder: true);
        bff.Where(p => p.Value).Select(p => p.Key).ShouldBe(["bff/csrf", "bff/login", "bff/login/mfa"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("POST", "/bff/step-up")]
    [InlineData("POST", "/bff/switch-tenant")]
    [InlineData("POST", "/bff/logout")]
    [InlineData("GET", "/api/v1/me/kontekst")]
    [InlineData("GET", "/api/v1/me/nawigacja")]
    public async Task Endpointy_BFF_i_kontekstu_bez_sesji_zwracaja_401(string method, string path)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("GET", "/api/v1/account")]
    [InlineData("POST", "/api/v1/account/change-password")]
    [InlineData("POST", "/api/v1/account/change-email")]
    [InlineData("POST", "/api/v1/account/confirm-email-change")]
    [InlineData("GET", "/api/v1/account/sessions")]
    [InlineData("POST", "/api/v1/account/sessions/revoke-all")]
    [InlineData("POST", "/api/v1/auth/logout")]
    public async Task Endpointy_chronione_bez_tokenu_zwracaja_401(string method, string path)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_bez_podpisu_alg_none_jest_odrzucany()
    {
        var header = Base64Url("""{"alg":"none","typ":"JWT"}""");
        var payload = Base64Url($$"""{"sub":"{{Guid.CreateVersion7()}}","sid":"{{Guid.CreateVersion7()}}","iss":"mojekpir","aud":"mojekpir-api","exp":{{factory.TimeProvider.GetUtcNow().AddHours(1).ToUnixTimeSeconds()}}}""");

        (await StatusAsync($"{header}.{payload}.")).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_podpisany_obcym_kluczem_ES256_jest_odrzucany()
    {
        using var foreign = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var token = Forge(new SigningCredentials(new ECDsaSecurityKey(foreign) { KeyId = "obcy" }, SecurityAlgorithms.EcdsaSha256));

        (await StatusAsync(token)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_HS256_podpisany_dowolnym_sekretem_jest_odrzucany()
    {
        var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) { KeyId = "obcy" };
        var token = Forge(new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        (await StatusAsync(token)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_z_prawdziwym_kid_ale_zmieniona_tresc_jest_odrzucany()
    {
        using var scope = factory.Services.CreateScope();
        var keys = scope.ServiceProvider.GetRequiredService<MojeKpir.Infrastructure.Identity.JwtKeyProvider>();
        var realKid = keys.SigningCredentials.Key.KeyId;
        using var foreign = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var token = Forge(new SigningCredentials(new ECDsaSecurityKey(foreign) { KeyId = realKid }, SecurityAlgorithms.EcdsaSha256));

        (await StatusAsync(token)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Poprawnie_podpisany_token_bez_istniejacej_sesji_jest_odrzucany()
    {
        using var scope = factory.Services.CreateScope();
        var keys = scope.ServiceProvider.GetRequiredService<MojeKpir.Infrastructure.Identity.JwtKeyProvider>();
        var token = Forge(keys.SigningCredentials);

        (await StatusAsync(token)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    private string Forge(SigningCredentials credentials)
    {
        var now = factory.TimeProvider.GetUtcNow();
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "mojekpir",
            Audience = "mojekpir-api",
            NotBefore = now.UtcDateTime,
            Expires = now.AddHours(1).UtcDateTime,
            SigningCredentials = credentials,
            Claims = new Dictionary<string, object> { ["sub"] = Guid.CreateVersion7().ToString(), ["sid"] = Guid.CreateVersion7().ToString() },
        });
    }

    private async Task<HttpStatusCode> StatusAsync(string bearer)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/account", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    private static string Base64Url(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
