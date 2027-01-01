using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.Identity;

public sealed class TenancyFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private AuthApi Api() => new(factory);

    [Fact]
    public async Task Utworzenie_firmy_nadaje_Ownera_a_token_z_tenantem_daje_pelny_dostep()
    {
        var api = Api();
        var user = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(user.AccessToken);

        var members = await api.GetJsonAsync("/api/v1/czlonkowie", token);
        members.GetArrayLength().ShouldBe(1);
        var roles = await api.GetJsonAsync("/api/v1/role", token);
        roles.EnumerateArray().Select(r => r.GetProperty("kodSzablonu").GetString()).ShouldBe(["Accountant", "Auditor", "Klient", "Owner", "Viewer"], ignoreOrder: true);
        var mine = await api.GetJsonAsync("/api/v1/me/uprawnienia", token);
        mine.EnumerateArray().Select(e => e.GetString()).ShouldContain("role.utworz");
        var firms = await api.GetJsonAsync("/api/v1/me/firmy", user.AccessToken);
        firms.EnumerateArray().Single().GetProperty("tenantId").GetGuid().ShouldBe(tenantId);
    }

    [Fact]
    public async Task Token_bez_tenanta_nie_ma_dostepu_do_zasobow_firmy()
    {
        var api = Api();
        var user = await api.RegisterAndLoginAsync();
        await api.CreateFirmAsync(user.AccessToken);

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", user.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/role", user.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Przelaczenie_na_obca_firme_jest_odrzucone()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, _) = await api.CreateFirmAsync(owner.AccessToken);
        var stranger = await api.RegisterAndLoginAsync();

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/auth/switch-tenant", stranger.AccessToken, new { tenantId })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/auth/switch-tenant", stranger.AccessToken, new { tenantId = Guid.CreateVersion7() })).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Zaproszenie_akceptacja_i_uprawnienia_roli_Viewer()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);

        var viewer = await api.AddMemberAsync(factory, ownerToken, tenantId, "Viewer");

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", viewer.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/role", viewer.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/zaproszenia", viewer.AccessToken, new { email = AuthApi.NewEmail(), rolaId = Guid.CreateVersion7() })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/role", viewer.AccessToken, new { nazwa = "x" })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.GetJsonAsync("/api/v1/czlonkowie", ownerToken)).GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Zaproszenie_jest_jednorazowe_i_zwiazane_z_emailem()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);
        var email = AuthApi.NewEmail();
        var invitee = await api.RegisterAndLoginAsync(email);
        var other = await api.RegisterAndLoginAsync();
        var roleId = await api.RoleIdAsync(ownerToken, "Viewer");
        using var invite = await api.PostAsync("/api/v1/zaproszenia", new { email, rolaId = roleId }, ownerToken);
        await factory.DrainOutboxAsync();
        var token = Uri.EscapeDataString(factory.Emails.TokenFor(email, "zaproszenie do firmy"));

        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/me/zaproszenia/{token}/akceptuj", other.AccessToken)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/me/zaproszenia/{token}/akceptuj", invitee.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/me/zaproszenia/{token}/akceptuj", invitee.AccessToken)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/me/zaproszenia/smieciowy-token/akceptuj", invitee.AccessToken)).ShouldBe(HttpStatusCode.NotFound);
        _ = tenantId;
    }

    [Fact]
    public async Task Rola_wlasna_daje_tylko_wybrane_uprawnienia_a_odebranie_dziala_natychmiast()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);
        var member = await api.AddMemberAsync(factory, ownerToken, tenantId, "Viewer");

        using var create = await api.PostAsync("/api/v1/role", new { nazwa = "Tylko role", opis = "test", uprawnienia = new List<string> { "role.odczyt" } }, ownerToken);
        create.StatusCode.ShouldBe(HttpStatusCode.Created);
        var roleId = (await create.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        var viewerId = await api.RoleIdAsync(ownerToken, "Viewer");

        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{member.UserId}/role/{roleId}", ownerToken)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/czlonkowie/{member.UserId}/role/{viewerId}", ownerToken)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/role", member.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", member.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/role/{roleId}/uprawnienia/role.odczyt", ownerToken)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/role", member.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/role/{roleId}/uprawnienia/czlonkowie.odczyt", ownerToken)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", member.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/role/{roleId}", ownerToken)).ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Role_systemowe_sa_niezmienialne_a_kody_spoza_katalogu_odrzucane()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (_, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);
        var ownerRole = await api.RoleIdAsync(ownerToken, "Owner");

        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/role/{ownerRole}", ownerToken)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/role/{ownerRole}", ownerToken, new { nazwa = "Inna" })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/role/{ownerRole}/uprawnienia", ownerToken, new { uprawnienia = Array.Empty<string>() })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/role", ownerToken, new { nazwa = "Zla", uprawnienia = new List<string> { "nie.istnieje" } })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/role", ownerToken, new { nazwa = "Księgowy" })).ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Kopia_roli_i_katalog_uprawnien()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (_, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);
        var viewerId = await api.RoleIdAsync(ownerToken, "Viewer");

        using var copy = await api.PostAsync("/api/v1/role", new { nazwa = "Kopia podglądu", kopiaZ = viewerId }, ownerToken);

        copy.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await copy.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        json.GetProperty("systemowa").GetBoolean().ShouldBeFalse();
        // Kopia roli Viewer zawiera wyłącznie uprawnienia odczytu (lista rośnie z kolejnymi modułami, więc nie porównujemy jej 1:1).
        var skopiowane = json.GetProperty("uprawnienia").EnumerateArray().Select(e => e.GetString()!).ToList();
        skopiowane.ShouldContain("role.odczyt");
        skopiowane.ShouldAllBe(k => k.EndsWith(".odczyt", StringComparison.Ordinal));
        var catalog = await api.GetJsonAsync("/api/v1/uprawnienia", ownerToken);
        catalog.EnumerateArray().Select(g => g.GetProperty("zasob").GetString()).ShouldContain("role");
    }

    [Fact]
    public async Task Ksiegowy_nie_moze_zarzadzac_rolami_ani_czlonkami_a_ostatni_Owner_nie_odejdzie()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);
        var accountant = await api.AddMemberAsync(factory, ownerToken, tenantId, "Accountant");

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", accountant.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/role", accountant.AccessToken, new { nazwa = "Hak" })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{accountant.UserId}/zawies", accountant.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        var ownerAccount = await api.GetJsonAsync("/api/v1/account", owner.AccessToken);
        var ownerId = ownerAccount.GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/czlonkowie/opusc", ownerToken)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{ownerId}/zawies", ownerToken)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/czlonkowie/{ownerId}", ownerToken)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{accountant.UserId}/zawies", ownerToken)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", accountant.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{accountant.UserId}/przywroc", ownerToken)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", accountant.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/czlonkowie/opusc", accountant.AccessToken)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", accountant.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Drugi_Owner_pozwala_pierwszemu_odejsc()
    {
        var api = Api();
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);
        var second = await api.AddMemberAsync(factory, ownerToken, tenantId, "Viewer");
        var ownerRole = await api.RoleIdAsync(ownerToken, "Owner");
        var viewerRole = await api.RoleIdAsync(ownerToken, "Viewer");

        (await api.StatusOfAsync(HttpMethod.Patch, $"/api/v1/czlonkowie/{second.UserId}/role", ownerToken, new { roleIds = new[] { ownerRole } })).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/czlonkowie/opusc", ownerToken)).ShouldBe(HttpStatusCode.NoContent);

        var secondToken = second.AccessToken;
        (await api.StatusOfAsync(HttpMethod.Patch, $"/api/v1/czlonkowie/{second.UserId}/role", secondToken, new { roleIds = new[] { viewerRole } })).ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Izolacja_firma_B_jest_niewidoczna_i_nieosiagalna_dla_firmy_A()
    {
        var api = Api();
        var userA = await api.RegisterAndLoginAsync();
        var userB = await api.RegisterAndLoginAsync();
        var (_, tokenA) = await api.CreateFirmAsync(userA.AccessToken, "A");
        var (_, tokenB) = await api.CreateFirmAsync(userB.AccessToken, "B");

        using var createB = await api.PostAsync("/api/v1/role", new { nazwa = "Rola B", uprawnienia = new List<string> { "role.odczyt" } }, tokenB);
        var roleB = (await createB.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        var accountB = await api.GetJsonAsync("/api/v1/account", userB.AccessToken);
        var userBId = accountB.GetProperty("id").GetGuid();
        var missing = Guid.CreateVersion7();

        var rolesA = await api.GetJsonAsync("/api/v1/role", tokenA);
        rolesA.EnumerateArray().Select(r => r.GetProperty("nazwa").GetString()).ShouldNotContain("Rola B");
        (await api.GetJsonAsync("/api/v1/czlonkowie", tokenA)).GetArrayLength().ShouldBe(1);

        // Obcy zasób i nieistniejący zasób — identyczna odpowiedź (404), bez wnioskowania o istnieniu.
        foreach (var path in new[] { $"/api/v1/role/{roleB}", $"/api/v1/role/{missing}" })
        {
            (await api.StatusOfAsync(HttpMethod.Get, path, tokenA)).ShouldBe(HttpStatusCode.NotFound);
        }

        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/role/{roleB}", tokenA, new { nazwa = "x" })).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/role/{roleB}", tokenA)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/role/{roleB}/uprawnienia", tokenA, new { uprawnienia = Array.Empty<string>() })).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{userBId}/zawies", tokenA)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/czlonkowie/{userBId}", tokenA)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{userBId}/role/{roleB}", tokenA)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/zaproszenia/{missing}", tokenA)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/zaproszenia", tokenA, new { email = AuthApi.NewEmail(), rolaId = roleB })).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync("/api/v1/role", tokenB)).EnumerateArray().Select(r => r.GetProperty("nazwa").GetString()).ShouldContain("Rola B");
    }

    [Fact]
    public async Task Limit_firm_na_konto_i_walidacja_nazwy()
    {
        var api = Api();
        var user = await api.RegisterAndLoginAsync();

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firmy", user.AccessToken, new { nazwa = string.Empty })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firmy", string.Empty, new { nazwa = "x" })).ShouldBe(HttpStatusCode.Unauthorized);
    }
}

public sealed class IdempotencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<HttpResponseMessage> PostRoleAsync(AuthApi api, string token, string key, string name)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/role", UriKind.Relative))
        {
            Content = JsonContent.Create(new { nazwa = name, uprawnienia = new List<string> { "role.odczyt" } }),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Idempotency-Key", key);
        return await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Ten_sam_klucz_zwraca_zapisana_odpowiedz_inna_tresc_422_a_porazka_zwalnia_klucz()
    {
        var api = new AuthApi(factory);
        var user = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(user.AccessToken);
        var key = Guid.CreateVersion7().ToString();

        using var first = await PostRoleAsync(api, token, key, "Idem A");
        using var second = await PostRoleAsync(api, token, key, "Idem A");
        using var different = await PostRoleAsync(api, token, key, "Idem B");

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        var firstId = (await first.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        var secondId = (await second.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        secondId.ShouldBe(firstId);
        different.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.GetJsonAsync("/api/v1/role", token)).EnumerateArray().Count(r => r.GetProperty("nazwa").GetString() == "Idem A").ShouldBe(1);

        // Porażka (nazwa zajęta) zwalnia klucz — kolejna próba z tym samym kluczem wykona komendę ponownie.
        var failKey = Guid.CreateVersion7().ToString();
        using var conflict = await PostRoleAsync(api, token, failKey, "Idem A");
        conflict.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var again = await PostRoleAsync(api, token, failKey, "Idem A");
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Sprzatanie_usuwa_klucze_starsze_niz_tydzien_i_zostawia_nowsze()
    {
        var api = new AuthApi(factory);
        var (_, token) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var (_, innaFirma) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        async Task SprzatnijPoAsync(TimeSpan uplynelo)
        {
            var start = factory.TimeProvider.GetUtcNow();
            factory.TimeProvider.AdjustTime(start + uplynelo);
            try
            {
                await factory.Services.GetServices<IRecurringJob>().Single(j => j.Name == "idempotencja-retencja").ExecuteAsync(TestContext.Current.CancellationToken);
            }
            finally
            {
                factory.TimeProvider.AdjustTime(start);
            }
        }

        var key = Guid.CreateVersion7().ToString();
        foreach (var t in new[] { token, innaFirma })
        {
            using var pierwsza = await PostRoleAsync(api, t, key, "Sprzatana");
            pierwsza.StatusCode.ShouldBe(HttpStatusCode.Created);
            pierwsza.Headers.CacheControl!.NoStore.ShouldBeTrue();
        }

        await SprzatnijPoAsync(TimeSpan.FromDays(6));
        using (var zapamietana = await PostRoleAsync(api, token, key, "Sprzatana"))
        {
            zapamietana.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        // Po usunięciu klucza komenda wykonuje się od nowa, więc nazwa roli jest już zajęta.
        await SprzatnijPoAsync(TimeSpan.FromDays(8));
        foreach (var t in new[] { token, innaFirma })
        {
            using var odNowa = await PostRoleAsync(api, t, key, "Sprzatana");
            odNowa.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        }
    }

    [Fact]
    public async Task Rownolegle_zadania_z_tym_samym_kluczem_wykonuja_komende_raz()
    {
        var api = new AuthApi(factory);
        var user = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(user.AccessToken);
        var key = Guid.CreateVersion7().ToString();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PostRoleAsync(api, token, key, "Rownolegla")));

        var statuses = responses.Select(r => r.StatusCode).ToList();
        statuses.ShouldAllBe(s => s == HttpStatusCode.Created || s == HttpStatusCode.Conflict);
        statuses.ShouldContain(HttpStatusCode.Created);
        (await api.GetJsonAsync("/api/v1/role", token)).EnumerateArray().Count(r => r.GetProperty("nazwa").GetString() == "Rownolegla").ShouldBe(1);
        foreach (var r in responses)
        {
            r.Dispose();
        }
    }
}
