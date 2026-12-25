using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.Identity;

public sealed class LogsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Rejestracja_logowanie_i_odswiezenie_nie_zostawiaja_hasel_ani_tokenow_w_logach()
    {
        var api = new AuthApi(factory);
        var email = AuthApi.NewEmail();
        const string password = "unikalne-haslo-do-testu-logow-123";

        using var register = await api.PostAsync("/api/v1/auth/register", new { email, password });
        await factory.DrainOutboxAsync();
        var confirmation = factory.Emails.TokenFor(email, "potwierdź adres");
        using var confirm = await api.PostAsync("/api/v1/auth/confirm-email", new { email, token = confirmation });
        using var login = await api.PostAsync("/api/v1/auth/login", new { email, password });
        var tokens = await AuthApi.ReadTokensAsync(login);
        using var wrong = await api.PostAsync("/api/v1/auth/login", new { email, password = "zle-haslo-do-testu-logow-456" });
        using var refresh = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = tokens.RefreshToken });

        var text = string.Join('\n', factory.LogSink.Texts);
        factory.LogSink.Events.Count.ShouldBeGreaterThan(0);
        foreach (var secret in new[] { password, "zle-haslo-do-testu-logow-456", confirmation, tokens.RefreshToken, tokens.AccessToken })
        {
            text.ShouldNotContain(secret);
        }
    }

    /// <summary>Token zaproszenia jest częścią ścieżki żądania, a ścieżka trafia do każdego wpisu logu z tego żądania.</summary>
    [Fact]
    public async Task Token_zaproszenia_ze_sciezki_nie_trafia_do_logow_ani_sladow()
    {
        var sciezki = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var sluchacz = new System.Diagnostics.ActivityListener
        {
            ShouldListenTo = z => z.Name == "Microsoft.AspNetCore",
            Sample = (ref System.Diagnostics.ActivityCreationOptions<System.Diagnostics.ActivityContext> _) => System.Diagnostics.ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => sciezki.Add(string.Join(' ', a.TagObjects.Select(t => $"{t.Key}={t.Value}"))),
        };
        factory.Services.GetService(typeof(OpenTelemetry.Trace.TracerProvider)).ShouldNotBeNull(); // w testach usługi w tle są wyłączone — śledzenie startuje tutaj
        System.Diagnostics.ActivitySource.AddActivityListener(sluchacz);
        var api = new AuthApi(factory);
        var konto = await api.RegisterAndLoginAsync();
        foreach (var trasa in new[] { "zaproszenia/{0}/akceptuj", "zaproszenia/{0}/odrzuc", "zaproszenia-biura/{0}/akceptuj" })
        {
            var token = "tajny-token-" + Guid.CreateVersion7().ToString("N");
            using var r = await api.PostAsync("/api/v1/me/" + string.Format(System.Globalization.CultureInfo.InvariantCulture, trasa, token), null, konto.AccessToken);
            ((int)r.StatusCode).ShouldBeInRange(400, 499);

            string.Join('\n', factory.LogSink.Texts).ShouldNotContain(token);
            factory.LogSink.Texts.ShouldContain(t => t.Contains("/me/zaproszenia", StringComparison.Ordinal) && t.Contains("***", StringComparison.Ordinal));
            string.Join('\n', sciezki).ShouldNotContain(token);
        }

        sciezki.ShouldContain(s => s.Contains("url.path=/api/v1/me/zaproszenia/***", StringComparison.Ordinal));
    }
}

public sealed class AuditTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(AuthApi Api, Guid TenantId, string Token)> OwnerAsync()
    {
        var api = new AuthApi(factory);
        var user = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(user.AccessToken);
        return (api, tenantId, token);
    }

    private static async Task<JsonElement> ListAsync(AuthApi api, string token, string query = "") =>
        (await api.GetJsonAsync("/api/v1/audyt" + query, token)).GetProperty("items");

    [Fact]
    public async Task Komendy_zmieniajace_stan_sa_audytowane_a_lancuch_jest_poprawny()
    {
        var (api, _, token) = await OwnerAsync();
        using var role = await api.PostAsync("/api/v1/role", new { nazwa = "Audytowana", uprawnienia = new List<string> { "role.odczyt" } }, token);
        role.StatusCode.ShouldBe(HttpStatusCode.Created);

        var items = await ListAsync(api, token);
        var actions = items.EnumerateArray().Select(e => e.GetProperty("action").GetString()).ToList();
        actions.ShouldContain("UtworzFirme");
        actions.ShouldContain("UtworzRole");
        var created = items.EnumerateArray().First(e => e.GetProperty("action").GetString() == "UtworzRole");
        created.GetProperty("resourceType").GetString().ShouldBe("rola");
        created.GetProperty("outcome").GetString().ShouldBe("Success");
        created.GetProperty("after").GetString()!.ShouldContain("Audytowana");

        using var verify = await api.PostAsync("/api/v1/audyt/weryfikacja", new { }, token);
        verify.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = await verify.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        result.GetProperty("ok").GetBoolean().ShouldBeTrue();
        result.GetProperty("checkedEntries").GetInt64().ShouldBeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task Porazka_komendy_zostawia_wpis_porazki_i_nie_zmienia_stanu()
    {
        var (api, _, token) = await OwnerAsync();

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/role", token, new { nazwa = "Księgowy" })).ShouldBe(HttpStatusCode.Conflict);

        var failure = (await ListAsync(api, token)).EnumerateArray().First(e => e.GetProperty("action").GetString() == "UtworzRole");
        failure.GetProperty("outcome").GetString().ShouldBe("Failure");
        failure.GetProperty("outcomeCode").GetString().ShouldBe("rola.nazwa_zajeta");
        (await api.GetJsonAsync("/api/v1/role", token)).EnumerateArray().Count(r => r.GetProperty("nazwa").GetString() == "Księgowy").ShouldBe(1);
    }

    [Fact]
    public async Task Odmowa_uprawnien_jest_audytowana_a_wartosci_wrazliwe_maskowane_w_przed_po()
    {
        var (api, tenantId, token) = await OwnerAsync();
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/role", viewer.AccessToken, new { nazwa = "Hak" })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/audyt", viewer.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        var items = (await ListAsync(api, token)).EnumerateArray().ToList();
        items.ShouldContain(e => e.GetProperty("outcomeCode").GetString() == "auth.brak_uprawnienia" && e.GetProperty("actorId").GetGuid() == viewer.UserId);
        var invite = items.First(e => e.GetProperty("action").GetString() == "ZaprosCzlonka");
        invite.GetProperty("after").GetString()!.ShouldContain("***");
    }

    [Fact]
    public async Task Rownolegle_komendy_jednego_tenanta_daja_ciagle_seq()
    {
        var (api, _, token) = await OwnerAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(i =>
            api.PostAsync("/api/v1/role", new { nazwa = $"Rownolegla {i}", uprawnienia = new List<string> { "role.odczyt" } }, token)));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created);
        var items = (await ListAsync(api, token, "?limit=200")).EnumerateArray().Select(e => e.GetProperty("seq").GetInt64()).Order().ToList();
        items.ShouldBe(Enumerable.Range(1, items.Count).Select(i => (long)i));
        items.Count.ShouldBeGreaterThanOrEqualTo(13);
        using var verify = await api.PostAsync("/api/v1/audyt/weryfikacja", new { }, token);
        (await verify.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("ok").GetBoolean().ShouldBeTrue();
        foreach (var r in responses)
        {
            r.Dispose();
        }
    }

    [Fact]
    public async Task Aplikacja_nie_moze_zmieniac_ani_usuwac_audytu_a_manipulacja_przez_ownera_jest_wykrywana()
    {
        var (api, tenantId, token) = await OwnerAsync();
        await using (var app = new NpgsqlConnection(factory.AppConnectionString))
        {
            await app.OpenAsync(TestContext.Current.CancellationToken);
            foreach (var sql in new[] { "UPDATE audit_entries SET action = 'x'", "DELETE FROM audit_entries", "TRUNCATE audit_entries" })
            {
                await using var command = new NpgsqlCommand(sql, app);
                var ex = await Should.ThrowAsync<PostgresException>(() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
                ex.SqlState.ShouldBe("42501");
            }
        }

        // Właściciel bazy omija trigger (wyłącza go) i zmienia treść wpisu — weryfikacja łańcucha musi to wykryć.
        var entries = await ListAsync(api, token);
        var target = entries.EnumerateArray().Last();
        var targetId = target.GetProperty("id").GetGuid();
        var seq = target.GetProperty("seq").GetInt64();
        await using (var owner = new NpgsqlConnection(factory.OwnerConnectionString))
        {
            await owner.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = new NpgsqlCommand(
                "ALTER TABLE audit_entries DISABLE TRIGGER audit_entries_no_update_delete; " +
                "SELECT set_config('app.current_tenant', @t, false); UPDATE audit_entries SET action = 'Sfalszowana' WHERE id = @id; " +
                "ALTER TABLE audit_entries ENABLE TRIGGER audit_entries_no_update_delete;", owner);
            command.Parameters.AddWithValue("id", targetId);
            command.Parameters.AddWithValue("t", tenantId.ToString());
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        using var verify = await api.PostAsync("/api/v1/audyt/weryfikacja", new { }, token);
        var result = await verify.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        result.GetProperty("ok").GetBoolean().ShouldBeFalse();
        result.GetProperty("brokenSeq").GetInt64().ShouldBe(seq);
    }

    [Fact]
    public async Task Audyt_jest_izolowany_miedzy_tenantami_a_rola_Auditor_ma_dostep()
    {
        var (api, tenantId, tokenA) = await OwnerAsync();
        var (_, _, tokenB) = await OwnerAsync();
        var auditor = await api.AddMemberAsync(factory, tokenA, tenantId, "Auditor");
        var entryA = (await ListAsync(api, tokenA)).EnumerateArray().First().GetProperty("id").GetGuid();
        var entryB = (await ListAsync(api, tokenB)).EnumerateArray().First().GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/audyt", auditor.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/audyt/weryfikacja", auditor.AccessToken, new { })).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/audyt/{entryA}", tokenA)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/audyt/{entryB}", tokenA)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/audyt/{Guid.CreateVersion7()}", tokenA)).ShouldBe(HttpStatusCode.NotFound);
        (await ListAsync(api, tokenA)).EnumerateArray().ShouldNotContain(e => e.GetProperty("id").GetGuid() == entryB);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/audyt", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Wykrycie_reuse_refresh_tokenu_trafia_do_lancucha_instancji()
    {
        var api = new AuthApi(factory);
        var user = await api.RegisterAndLoginAsync();
        using var rotate = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = user.RefreshToken });
        using var reuse = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = user.RefreshToken });
        reuse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        await factory.DrainOutboxAsync();

        await using var owner = new NpgsqlConnection(factory.OwnerConnectionString);
        await owner.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM audit_entries WHERE tenant_id IS NULL AND action = 'WykrytoPonowneUzycieTokenu' AND resource_id = @s", owner);
        command.Parameters.AddWithValue("s", user.SessionId.ToString());
        ((long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBe(1);
    }
}
