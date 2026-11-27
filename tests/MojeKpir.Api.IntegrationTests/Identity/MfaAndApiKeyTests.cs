using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.Identity;

internal static class TotpTestSupport
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Kod TOTP (RFC 6238, SHA-1) dla sekretu base32 w danej chwili — niezależna implementacja po stronie testu.</summary>
    [SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "RFC 6238 wymaga HMAC-SHA1.")]
    public static string Code(string secret, DateTimeOffset now, int stepOffset = 0)
    {
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in secret)
        {
            buffer = (buffer << 5) | Alphabet.IndexOf(c, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        var counter = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, (now.ToUnixTimeSeconds() / 30) + stepOffset);
        var hash = HMACSHA1.HashData(bytes.ToArray().AsSpan(), counter.AsSpan());
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("000000", System.Globalization.CultureInfo.InvariantCulture);
    }
}

public sealed class MfaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private AuthApi Api() => new(factory);

    private async Task<(AuthApi Api, string Email, Tokens Tokens, string Secret, string[] Recovery)> EnableMfaAsync()
    {
        var api = Api();
        var email = AuthApi.NewEmail();
        var tokens = await api.RegisterAndLoginAsync(email);
        using var setup = await api.PostAsync("/api/v1/account/mfa/setup", null, tokens.AccessToken);
        setup.StatusCode.ShouldBe(HttpStatusCode.OK);
        var setupJson = await setup.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        setupJson.GetProperty("otpAuthUri").GetString()!.ShouldStartWith("otpauth://totp/");
        var secret = setupJson.GetProperty("secret").GetString()!;

        using var confirm = await api.PostAsync("/api/v1/account/mfa/confirm", new { code = TotpTestSupport.Code(secret, factory.TimeProvider.GetUtcNow()) }, tokens.AccessToken);
        confirm.StatusCode.ShouldBe(HttpStatusCode.OK);
        var recovery = (await confirm.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("recoveryCodes").EnumerateArray().Select(e => e.GetString()!).ToArray();
        recovery.Length.ShouldBe(10);
        factory.TimeProvider.Advance(TimeSpan.FromSeconds(31)); // kolejny krok TOTP — kod z kroku potwierdzenia jest zużyty
        return (api, email, tokens, secret, recovery);
    }

    private static async Task<(string MfaToken, HttpStatusCode Status)> FirstFactorAsync(AuthApi api, string email)
    {
        using var login = await api.PostAsync("/api/v1/auth/login", new { email, password = AuthApi.Password });
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await login.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        json.GetProperty("mfaRequired").GetBoolean().ShouldBeTrue();
        json.TryGetProperty("accessToken", out _).ShouldBeFalse();
        return (json.GetProperty("mfaToken").GetString()!, login.StatusCode);
    }

    [Fact]
    public async Task Logowanie_z_MFA_wymaga_drugiego_skladnika_a_kod_nie_moze_byc_uzyty_dwukrotnie()
    {
        var (api, email, _, secret, _) = await EnableMfaAsync();
        var (mfaToken, _) = await FirstFactorAsync(api, email);
        var now = factory.TimeProvider.GetUtcNow();

        using var wrong = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken, code = "000000" });
        wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var forged = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken = "podrobiony", code = TotpTestSupport.Code(secret, now) });
        forged.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var code = TotpTestSupport.Code(secret, now);
        using var ok = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken, code });
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        var tokens = await AuthApi.ReadTokensAsync(ok);
        (await api.AccountStatusAsync(tokens.AccessToken)).ShouldBe(HttpStatusCode.OK);

        var (mfaToken2, _) = await FirstFactorAsync(api, email);
        using var replay = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken = mfaToken2, code });
        replay.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var next = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken = mfaToken2, code = TotpTestSupport.Code(secret, now, 1) });
        next.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Kody_odzyskiwania_sa_jednorazowe()
    {
        var (api, email, _, _, recovery) = await EnableMfaAsync();
        var (mfaToken, _) = await FirstFactorAsync(api, email);

        using var first = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken, code = recovery[0] });
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        var (mfaToken2, _) = await FirstFactorAsync(api, email);
        using var second = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken = mfaToken2, code = recovery[0] });
        second.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var other = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken = mfaToken2, code = recovery[1] });
        other.StatusCode.ShouldBe(HttpStatusCode.OK);
        var tokens = await AuthApi.ReadTokensAsync(other);
        var status = await api.GetJsonAsync("/api/v1/account/mfa", tokens.AccessToken);
        status.GetProperty("enabled").GetBoolean().ShouldBeTrue();
        status.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(8);
    }

    [Fact]
    public async Task Blokada_po_serii_blednych_kodow_odrzuca_nawet_poprawny_kod()
    {
        var (api, email, _, secret, _) = await EnableMfaAsync();
        var (mfaToken, _) = await FirstFactorAsync(api, email);
        for (var i = 0; i < 5; i++)
        {
            using var bad = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken, code = "111111" });
            bad.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var locked = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken, code = TotpTestSupport.Code(secret, factory.TimeProvider.GetUtcNow()) });
        locked.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(16));
        var (fresh, _) = await FirstFactorAsync(api, email);
        using var after = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken = fresh, code = TotpTestSupport.Code(secret, factory.TimeProvider.GetUtcNow()) });
        after.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Operacje_krytyczne_wymagaja_step_up_ktory_wygasa()
    {
        var (api, email, _, secret, _) = await EnableMfaAsync();
        var (mfaToken, _) = await FirstFactorAsync(api, email);
        using var login = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken, code = TotpTestSupport.Code(secret, factory.TimeProvider.GetUtcNow()) });
        var tokens = await AuthApi.ReadTokensAsync(login);

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/account/mfa/recovery-codes", tokens.AccessToken)).ShouldBe(HttpStatusCode.OK);

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(11));
        using var refresh = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = tokens.RefreshToken });
        var refreshed = await AuthApi.ReadTokensAsync(refresh);
        using var denied = await api.PostAsync("/api/v1/account/mfa/recovery-codes", null, refreshed.AccessToken);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await denied.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("auth.step_up_wymagany");

        using var wrongStepUp = await api.PostAsync("/api/v1/auth/step-up", new { code = "000000" }, refreshed.AccessToken);
        wrongStepUp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var stepUp = await api.PostAsync("/api/v1/auth/step-up", new { code = TotpTestSupport.Code(secret, factory.TimeProvider.GetUtcNow()) }, refreshed.AccessToken);
        stepUp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var elevated = (await stepUp.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("accessToken").GetString()!;
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/account/mfa/recovery-codes", elevated)).ShouldBe(HttpStatusCode.OK);
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(9));
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/account/mfa/recovery-codes", elevated)).ShouldBe(HttpStatusCode.OK);
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(2));
        using var refreshedAgain = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = refreshed.RefreshToken });
        var afterWindow = await AuthApi.ReadTokensAsync(refreshedAgain);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/account/mfa/recovery-codes", afterWindow.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Wylaczenie_MFA_jest_dozwolone_tylko_poza_rolami_uprzywilejowanymi()
    {
        var api = Api();
        var email = AuthApi.NewEmail();
        var first = await api.RegisterAndLoginAsync(email);
        using var setup = await api.PostAsync("/api/v1/account/mfa/setup", null, first.AccessToken);
        var secret = (await setup.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("secret").GetString()!;
        using var confirm = await api.PostAsync("/api/v1/account/mfa/confirm", new { code = TotpTestSupport.Code(secret, factory.TimeProvider.GetUtcNow()) }, first.AccessToken);
        confirm.StatusCode.ShouldBe(HttpStatusCode.OK);
        factory.TimeProvider.Advance(TimeSpan.FromSeconds(31));
        var (mfaToken, _) = await FirstFactorAsync(api, email);
        using var login = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken, code = TotpTestSupport.Code(secret, factory.TimeProvider.GetUtcNow()) });
        var tokens = await AuthApi.ReadTokensAsync(login);
        await api.CreateFirmAsync(tokens.AccessToken);

        (await api.StatusOfAsync(HttpMethod.Delete, "/api/v1/account/mfa", tokens.AccessToken)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        var plain = await api.RegisterAndLoginAsync();
        using var plainSetup = await api.PostAsync("/api/v1/account/mfa/setup", null, plain.AccessToken);
        var plainSecret = (await plainSetup.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("secret").GetString()!;
        factory.TimeProvider.Advance(TimeSpan.FromSeconds(31));
        using var plainConfirm = await api.PostAsync("/api/v1/account/mfa/confirm", new { code = TotpTestSupport.Code(plainSecret, factory.TimeProvider.GetUtcNow()) }, plain.AccessToken);
        plainConfirm.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Delete, "/api/v1/account/mfa", plain.AccessToken)).ShouldBe(HttpStatusCode.NoContent);
    }
}

public sealed class MfaEnforcementTests : IClassFixture<MfaEnforcementTests.EnforcingFactory>
{
    private readonly EnforcingFactory _factory;

    public MfaEnforcementTests(EnforcingFactory factory) => _factory = factory;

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
    public async Task Owner_bez_MFA_dostaje_403_mfa_wymagane_na_zasobach_firmy_ale_moze_skonfigurowac_MFA()
    {
        var api = new AuthApi(_factory);
        var email = AuthApi.NewEmail();
        var user = await api.RegisterAndLoginAsync(email);
        var (tenantId, token) = await api.CreateFirmAsync(user.AccessToken);

        using var denied = await api.SendAsync(HttpMethod.Get, "/api/v1/czlonkowie", bearer: token);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await denied.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("mfa_wymagane");
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/account/mfa", token)).ShouldBe(HttpStatusCode.OK);

        using var setup = await api.PostAsync("/api/v1/account/mfa/setup", null, token);
        var secret = (await setup.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("secret").GetString()!;
        using var confirm = await api.PostAsync("/api/v1/account/mfa/confirm", new { code = TotpTestSupport.Code(secret, _factory.TimeProvider.GetUtcNow()) }, token);
        confirm.StatusCode.ShouldBe(HttpStatusCode.OK);
        _factory.TimeProvider.Advance(TimeSpan.FromSeconds(31));

        using var login = await api.PostAsync("/api/v1/auth/login", new { email, password = AuthApi.Password });
        var mfaToken = (await login.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("mfaToken").GetString()!;
        using var second = await api.PostAsync("/api/v1/auth/login/mfa", new { mfaToken, code = TotpTestSupport.Code(secret, _factory.TimeProvider.GetUtcNow()) });
        var withMfa = await AuthApi.ReadTokensAsync(second);
        var tenantToken = await api.SwitchAsync(withMfa.AccessToken, tenantId);

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", tenantToken)).ShouldBe(HttpStatusCode.OK);
    }
}

public sealed class ApiKeyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private AuthApi Api() => new(factory);

    private static async Task<(string Id, string Key)> CreateKeyAsync(AuthApi api, string token, IEnumerable<string> permissions, int days = 30)
    {
        using var create = await api.PostAsync("/api/v1/klucze-api", new { nazwa = "Integracja", uprawnienia = permissions.ToList(), dniWaznosci = days }, token);
        create.StatusCode.ShouldBe(HttpStatusCode.Created);
        create.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var json = await create.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return (json.GetProperty("klucz").GetProperty("id").GetString()!, json.GetProperty("sekret").GetString()!);
    }

    private static async Task<HttpResponseMessage> WithKeyAsync(AuthApi api, HttpMethod method, string path, string key, bool xHeader = false, object? body = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (xHeader)
        {
            request.Headers.Add("X-Api-Key", key);
        }
        else
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("ApiKey", key);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Klucz_dziala_w_zakresie_a_poza_zakresem_i_na_operacjach_niedozwolonych_daje_403()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        var (id, key) = await CreateKeyAsync(api, token, ["czlonkowie.odczyt", "role.odczyt"]);

        using var members = await WithKeyAsync(api, HttpMethod.Get, "/api/v1/czlonkowie", key);
        using var viaHeader = await WithKeyAsync(api, HttpMethod.Get, "/api/v1/role", key, xHeader: true);
        members.StatusCode.ShouldBe(HttpStatusCode.OK);
        viaHeader.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var createRole = await WithKeyAsync(api, HttpMethod.Post, "/api/v1/role", key, body: new { nazwa = "Hak" });
        using var listKeys = await WithKeyAsync(api, HttpMethod.Get, "/api/v1/klucze-api", key);
        using var createKey = await WithKeyAsync(api, HttpMethod.Post, "/api/v1/klucze-api", key, body: new { nazwa = "x", uprawnienia = new List<string> { "role.odczyt" }, dniWaznosci = 1 });
        using var invitations = await WithKeyAsync(api, HttpMethod.Post, "/api/v1/zaproszenia", key, body: new { email = "x@example.test", rolaId = Guid.CreateVersion7() });
        createRole.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        listKeys.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        createKey.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        invitations.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await createRole.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("auth.klucz_api_niedozwolony");

        // Endpointy konta/MFA/step-up/zmiany firmy nie przyjmują kluczy API (brak sesji użytkownika).
        foreach (var (method, path) in new[] { (HttpMethod.Get, "/api/v1/account/mfa"), (HttpMethod.Post, "/api/v1/auth/step-up"), (HttpMethod.Post, "/api/v1/account/mfa/setup"), (HttpMethod.Get, "/api/v1/me/firmy") })
        {
            using var response = await WithKeyAsync(api, method, path, key, body: method == HttpMethod.Post ? new { code = "000000" } : null);
            response.StatusCode.ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized, HttpStatusCode.BadRequest);
            response.StatusCode.ShouldNotBe(HttpStatusCode.OK);
        }

        var (_, narrow) = await CreateKeyAsync(api, token, ["czlonkowie.odczyt"]);
        using var outOfScope = await WithKeyAsync(api, HttpMethod.Get, "/api/v1/role", narrow);
        outOfScope.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await outOfScope.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("auth.brak_uprawnienia");

        var listed = await api.GetJsonAsync("/api/v1/klucze-api", token);
        var text = listed.ToString();
        text.ShouldNotContain(key);
        listed.EnumerateArray().Select(k => k.GetProperty("id").GetString()).ShouldContain(id);
    }

    [Fact]
    public async Task Klucz_odwolany_wygasly_lub_zly_daje_401_a_obcy_tenant_404()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        using var createdRole = await api.PostAsync("/api/v1/role", new { nazwa = "Inna rola" }, otherToken);
        var foreignRole = (await createdRole.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        var (revokedId, revokedKey) = await CreateKeyAsync(api, token, ["role.odczyt"]);
        var (_, shortKey) = await CreateKeyAsync(api, token, ["role.odczyt"], days: 1);
        var (_, goodKey) = await CreateKeyAsync(api, token, ["role.odczyt"]);

        using var foreign = await WithKeyAsync(api, HttpMethod.Get, $"/api/v1/role/{foreignRole}", goodKey);
        foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/klucze-api/{revokedId}", token)).ShouldBe(HttpStatusCode.NoContent);
        using var revoked = await WithKeyAsync(api, HttpMethod.Get, "/api/v1/role", revokedKey);
        revoked.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var garbage = await WithKeyAsync(api, HttpMethod.Get, "/api/v1/role", "mkp_nie-klucz");
        using var wrongSecret = await WithKeyAsync(api, HttpMethod.Get, "/api/v1/role", goodKey[..^3] + "xyz");
        garbage.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        wrongSecret.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        factory.TimeProvider.Advance(TimeSpan.FromDays(2));
        using var expired = await WithKeyAsync(api, HttpMethod.Get, "/api/v1/role", shortKey);
        expired.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Tworzenie_klucza_wymaga_step_up_zakresu_nie_wiekszego_niz_wlasny_i_wygasania()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/klucze-api", token, new { nazwa = "x", uprawnienia = new List<string> { "role.odczyt" }, dniWaznosci = 0 })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/klucze-api", token, new { nazwa = "x", uprawnienia = new List<string> { "role.odczyt" }, dniWaznosci = 3000 })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/klucze-api", token, new { nazwa = "x", uprawnienia = new List<string> { "nie.istnieje" }, dniWaznosci = 5 })).ShouldBe(HttpStatusCode.BadRequest);

        // Rola własna z prawem zarządzania kluczami, ale bez czlonkowie.odczyt: klucz nie może dostać więcej niż twórca.
        using var role = await api.PostAsync("/api/v1/role", new { nazwa = "Klucze", uprawnienia = new List<string> { "klucze-api.zarzadzaj", "role.odczyt" } }, token);
        var roleId = (await role.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        var member = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{member.UserId}/role/{roleId}", token)).ShouldBe(HttpStatusCode.NoContent);
        using var memberLogin = await api.PostAsync("/api/v1/auth/login", new { email = member.Email, password = AuthApi.Password });
        var memberTokens = await AuthApi.ReadTokensAsync(memberLogin);
        var memberToken = await api.SwitchAsync(memberTokens.AccessToken, tenantId);

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/klucze-api", memberToken, new { nazwa = "x", uprawnienia = new List<string> { "role.utworz" }, dniWaznosci = 5 })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/klucze-api", memberToken, new { nazwa = "x", uprawnienia = new List<string> { "role.odczyt" }, dniWaznosci = 5 })).ShouldBe(HttpStatusCode.Created);
    }
}
