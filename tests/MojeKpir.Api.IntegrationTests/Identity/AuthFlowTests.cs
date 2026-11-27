using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.Identity;

public sealed class AuthFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private AuthApi Api() => new(factory);

    [Fact]
    public async Task Pelny_przeplyw_rejestracja_potwierdzenie_logowanie_refresh_wylogowanie()
    {
        var api = Api();
        var email = AuthApi.NewEmail();

        var tokens = await api.RegisterAndLoginAsync(email);

        using var account = await api.SendAsync(HttpMethod.Get, "/api/v1/account", bearer: tokens.AccessToken);
        account.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await account.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        json.GetProperty("email").GetString().ShouldBe(email);

        using var refresh = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = tokens.RefreshToken });
        refresh.StatusCode.ShouldBe(HttpStatusCode.OK);
        refresh.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var rotated = await AuthApi.ReadTokensAsync(refresh);
        rotated.RefreshToken.ShouldNotBe(tokens.RefreshToken);
        rotated.SessionId.ShouldBe(tokens.SessionId);

        using var logout = await api.PostAsync("/api/v1/auth/logout", null, rotated.AccessToken);
        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await api.AccountStatusAsync(rotated.AccessToken)).ShouldBe(HttpStatusCode.Unauthorized);
        using var afterLogout = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = rotated.RefreshToken });
        afterLogout.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Ponowne_uzycie_starego_refresh_zwraca_401_odwoluje_sesje_i_wysyla_alarm()
    {
        var api = Api();
        var email = AuthApi.NewEmail();
        var first = await api.RegisterAndLoginAsync(email);
        using var rotate = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = first.RefreshToken });
        var second = await AuthApi.ReadTokensAsync(rotate);

        using var reuse = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = first.RefreshToken });

        reuse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var newest = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = second.RefreshToken });
        newest.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await api.AccountStatusAsync(second.AccessToken)).ShouldBe(HttpStatusCode.Unauthorized);
        await factory.DrainOutboxAsync();
        await factory.DrainOutboxAsync();
        factory.Emails.Last(email, "alarm bezpieczeństwa").ShouldNotBeNull();
    }

    [Fact]
    public async Task Logowanie_przed_potwierdzeniem_emaila_jest_odrzucone_dopiero_po_poprawnym_hasle()
    {
        var api = Api();
        var email = AuthApi.NewEmail();
        using var register = await api.PostAsync("/api/v1/auth/register", new { email, password = AuthApi.Password });
        register.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using var right = await api.PostAsync("/api/v1/auth/login", new { email, password = AuthApi.Password });
        using var wrong = await api.PostAsync("/api/v1/auth/login", new { email, password = "zle haslo zle haslo" });

        right.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logowanie_zle_haslo_i_nieistniejace_konto_sa_nieodroznialne()
    {
        var api = Api();
        var email = AuthApi.NewEmail();
        await api.RegisterAndConfirmAsync(email);

        using var wrong = await api.PostAsync("/api/v1/auth/login", new { email, password = "zle haslo zle haslo" });
        using var unknown = await api.PostAsync("/api/v1/auth/login", new { email = AuthApi.NewEmail(), password = "zle haslo zle haslo" });

        wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await Normalize(wrong).ShouldBe(await Normalize(unknown));
    }

    [Fact]
    public async Task Blokada_po_serii_nieudanych_prob_odrzuca_nawet_poprawne_haslo_bez_ujawniania()
    {
        var api = Api();
        var email = AuthApi.NewEmail();
        await api.RegisterAndConfirmAsync(email);
        for (var i = 0; i < 5; i++)
        {
            using var bad = await api.PostAsync("/api/v1/auth/login", new { email, password = "zle haslo zle haslo" });
            bad.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var locked = await api.PostAsync("/api/v1/auth/login", new { email, password = AuthApi.Password });
        using var wrong = await api.PostAsync("/api/v1/auth/login", new { email, password = "zle haslo zle haslo" });

        locked.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await Normalize(locked).ShouldBe(await Normalize(wrong));
    }

    [Fact]
    public async Task Rejestracja_i_forgot_password_maja_identyczna_odpowiedz_dla_istniejacego_i_nowego_konta()
    {
        var api = Api();
        var existing = AuthApi.NewEmail();
        await api.RegisterAndConfirmAsync(existing);

        using var registerExisting = await api.PostAsync("/api/v1/auth/register", new { email = existing, password = AuthApi.Password });
        using var registerNew = await api.PostAsync("/api/v1/auth/register", new { email = AuthApi.NewEmail(), password = AuthApi.Password });
        using var forgotExisting = await api.PostAsync("/api/v1/auth/forgot-password", new { email = existing });
        using var forgotNew = await api.PostAsync("/api/v1/auth/forgot-password", new { email = AuthApi.NewEmail() });
        using var resendExisting = await api.PostAsync("/api/v1/auth/resend-confirmation", new { email = existing });
        using var resendNew = await api.PostAsync("/api/v1/auth/resend-confirmation", new { email = AuthApi.NewEmail() });

        registerExisting.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await Normalize(registerExisting).ShouldBe(await Normalize(registerNew));
        await Normalize(forgotExisting).ShouldBe(await Normalize(forgotNew));
        await Normalize(resendExisting).ShouldBe(await Normalize(resendNew));
        forgotNew.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Reset_hasla_odwoluje_wszystkie_sesje_i_pozwala_zalogowac_sie_nowym_haslem()
    {
        var api = Api();
        var email = AuthApi.NewEmail();
        var tokens = await api.RegisterAndLoginAsync(email);
        using var forgot = await api.PostAsync("/api/v1/auth/forgot-password", new { email });
        forgot.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await factory.DrainOutboxAsync();
        var resetToken = factory.Emails.TokenFor(email, "reset hasła");

        using var reset = await api.PostAsync("/api/v1/auth/reset-password", new { email, token = resetToken, newPassword = "zupelnie nowe haslo 123" });

        reset.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await api.AccountStatusAsync(tokens.AccessToken)).ShouldBe(HttpStatusCode.Unauthorized);
        using var oldRefresh = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = tokens.RefreshToken });
        oldRefresh.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var reuseToken = await api.PostAsync("/api/v1/auth/reset-password", new { email, token = resetToken, newPassword = "jeszcze inne haslo 123" });
        reuseToken.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await api.LoginAsync(email, "zupelnie nowe haslo 123")).AccessToken.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Zmiana_hasla_wymaga_obecnego_i_odwoluje_inne_sesje_ale_nie_biezaca()
    {
        var api = Api();
        var email = AuthApi.NewEmail();
        var current = await api.RegisterAndLoginAsync(email);
        var other = await api.LoginAsync(email);

        using var wrong = await api.PostAsync("/api/v1/account/change-password", new { currentPassword = "nieprawidlowe haslo", newPassword = "zupelnie nowe haslo 123" }, current.AccessToken);
        using var ok = await api.PostAsync("/api/v1/account/change-password", new { currentPassword = AuthApi.Password, newPassword = "zupelnie nowe haslo 123" }, current.AccessToken);

        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ok.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await api.AccountStatusAsync(current.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.AccountStatusAsync(other.AccessToken)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Odwolanie_sesji_dziala_przed_wygasnieciem_access_tokenu_i_lista_sesji_oznacza_biezaca()
    {
        var api = Api();
        var email = AuthApi.NewEmail();
        var current = await api.RegisterAndLoginAsync(email);
        var other = await api.LoginAsync(email);

        using var list = await api.SendAsync(HttpMethod.Get, "/api/v1/account/sessions", bearer: current.AccessToken);
        var sessions = await list.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        sessions.GetArrayLength().ShouldBe(2);
        sessions.EnumerateArray().Single(s => s.GetProperty("isCurrent").GetBoolean()).GetProperty("id").GetGuid().ShouldBe(current.SessionId);

        using var rename = await api.SendAsync(HttpMethod.Patch, $"/api/v1/account/sessions/{other.SessionId}", new { name = "Laptop" }, current.AccessToken);
        rename.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var revoke = await api.SendAsync(HttpMethod.Delete, $"/api/v1/account/sessions/{other.SessionId}", bearer: current.AccessToken);
        revoke.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await api.AccountStatusAsync(other.AccessToken)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.AccountStatusAsync(current.AccessToken)).ShouldBe(HttpStatusCode.OK);
        using var foreign = await api.SendAsync(HttpMethod.Delete, $"/api/v1/account/sessions/{Guid.CreateVersion7()}", bearer: current.AccessToken);
        foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cudza_sesja_nie_moze_byc_odwolana_ani_nazwana()
    {
        var api = Api();
        var mine = await api.RegisterAndLoginAsync();
        var theirs = await api.RegisterAndLoginAsync();

        using var revoke = await api.SendAsync(HttpMethod.Delete, $"/api/v1/account/sessions/{theirs.SessionId}", bearer: mine.AccessToken);
        using var rename = await api.SendAsync(HttpMethod.Patch, $"/api/v1/account/sessions/{theirs.SessionId}", new { name = "x" }, mine.AccessToken);

        revoke.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        rename.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await api.AccountStatusAsync(theirs.AccessToken)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Wyloguj_wszedzie_odwoluje_wszystkie_sesje()
    {
        var api = Api();
        var email = AuthApi.NewEmail();
        var a = await api.RegisterAndLoginAsync(email);
        var b = await api.LoginAsync(email);

        using var all = await api.PostAsync("/api/v1/account/sessions/revoke-all", null, a.AccessToken);

        all.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await api.AccountStatusAsync(a.AccessToken)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.AccountStatusAsync(b.AccessToken)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Zmiana_emaila_wymaga_potwierdzenia_na_nowy_adres_i_powiadamia_stary()
    {
        var api = Api();
        var oldEmail = AuthApi.NewEmail();
        var newEmail = AuthApi.NewEmail();
        var tokens = await api.RegisterAndLoginAsync(oldEmail);

        using var change = await api.PostAsync("/api/v1/account/change-email", new { newEmail, currentPassword = AuthApi.Password }, tokens.AccessToken);
        change.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await factory.DrainOutboxAsync();
        factory.Emails.Last(oldEmail, "zażądano zmiany").ShouldNotBeNull();
        var token = factory.Emails.TokenFor(newEmail, "nowy adres");
        using var confirm = await api.PostAsync("/api/v1/account/confirm-email-change", new { newEmail, token }, tokens.AccessToken);

        confirm.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await api.LoginAsync(newEmail)).AccessToken.ShouldNotBeNullOrEmpty();
        using var oldLogin = await api.PostAsync("/api/v1/auth/login", new { email = oldEmail, password = AuthApi.Password });
        oldLogin.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Wygasniety_access_token_jest_odrzucany()
    {
        var api = Api();
        var tokens = await api.RegisterAndLoginAsync();
        (await api.AccountStatusAsync(tokens.AccessToken)).ShouldBe(HttpStatusCode.OK);

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(11));

        (await api.AccountStatusAsync(tokens.AccessToken)).ShouldBe(HttpStatusCode.Unauthorized);
        using var refresh = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = tokens.RefreshToken });
        refresh.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Walidacja_odrzuca_slabe_haslo_zly_email_i_nieznane_pola()
    {
        var api = Api();

        using var shortPassword = await api.PostAsync("/api/v1/auth/register", new { email = AuthApi.NewEmail(), password = "krotkie" });
        using var badEmail = await api.PostAsync("/api/v1/auth/register", new { email = "nie-email", password = AuthApi.Password });
        using var unknownField = await api.PostAsync("/api/v1/auth/register", new { email = AuthApi.NewEmail(), password = AuthApi.Password, isAdmin = true });

        shortPassword.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        badEmail.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        unknownField.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static async Task<string> Normalize(HttpResponseMessage response)
    {
        var headers = string.Join(
            ';',
            response.Headers.Concat(response.Content.Headers)
                .Where(h => h.Key is not ("Date" or "Content-Length"))
                .OrderBy(h => h.Key, StringComparer.Ordinal)
                .Select(h => $"{h.Key}={string.Join(',', h.Value)}"));
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var normalizedBody = System.Text.RegularExpressions.Regex.Replace(body, "\"traceId\":\"[^\"]*\"", "\"traceId\":\"-\"");
        return $"{(int)response.StatusCode}|{headers}|{normalizedBody}";
    }
}

internal static class StringShouldExtensions
{
    public static Task ShouldBe(this Task<string> actual, string expected) => ShouldBeAsync(actual, expected);

    private static async Task ShouldBeAsync(Task<string> actual, string expected) => (await actual).ShouldBe(expected);
}
