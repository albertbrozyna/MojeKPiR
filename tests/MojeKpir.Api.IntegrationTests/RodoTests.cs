using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Rodo;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

public sealed class RodoTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Rodo = "/api/v1/rodo";

    private async Task<(AuthApi Api, string Owner, Guid TenantId, string Viewer)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(login.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        return (api, token, tenantId, viewer.AccessToken);
    }

    private async Task<long> CountAsync(string sql, Guid tenantId)
    {
        await using var conn = new NpgsqlConnection(factory.OwnerConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using (var ustaw = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false)", conn))
        {
            ustaw.Parameters.AddWithValue("t", tenantId.ToString());
            await ustaw.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        }

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("t", tenantId);
        return (long)(await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public async Task Eksport_i_anonimizacja_kontrahenta_authz_walidacja_i_happy_path()
    {
        var (api, owner, tenantId, viewer) = await SetupAsync();
        var kontrahent = await ZalacznikiTestData.CreateKontrahentAsync(api, owner, "Jan Kowalski", "5260250274");

        (await api.StatusOfAsync(HttpMethod.Get, $"{Rodo}/kontrahenci/{kontrahent}/dane", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Rodo}/kontrahenci/{kontrahent}/dane", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Rodo}/kontrahenci/{kontrahent}/anonimizuj", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Rodo}/kontrahenci/{kontrahent}/anonimizuj", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Rodo}/kontrahenci/{Guid.CreateVersion7()}/dane", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Rodo}/kontrahenci/{Guid.CreateVersion7()}/anonimizuj", owner)).ShouldBe(HttpStatusCode.NotFound);

        var dane = await api.GetJsonAsync($"{Rodo}/kontrahenci/{kontrahent}/dane", owner);
        dane.TryGetProperty("dane", out _).ShouldBeTrue(dane.ToString());
        dane.GetProperty("dane").GetProperty("kontrahent").GetProperty("nazwa").GetString().ShouldBe("Jan Kowalski", dane.ToString());

        using var anon = await api.PostAsync($"{Rodo}/kontrahenci/{kontrahent}/anonimizuj", null, owner);
        anon.StatusCode.ShouldBe(HttpStatusCode.OK, await anon.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var drugi = await api.PostAsync($"{Rodo}/kontrahenci/{kontrahent}/anonimizuj", null, owner);
        drugi.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var po = (await api.GetJsonAsync($"/api/v1/kontrahenci/{kontrahent}", owner)).GetProperty("data").GetProperty("kontrahent");
        po.GetProperty("nazwa").GetString().ShouldBe("[zanonimizowano]", po.ToString());
        po.TryGetProperty("identyfikator", out var identyfikator).ShouldBeTrue(po.ToString());
        identyfikator.ValueKind.ShouldBe(JsonValueKind.Null);
        (await CountAsync("SELECT count(*) FROM rodo_anonimizacje WHERE tenant_id = @t", tenantId)).ShouldBe(1);
    }

    [Fact]
    public async Task Konto_eksport_anonimizacja_i_blokada_jedynego_wlasciciela()
    {
        var (api, owner, _, _) = await SetupAsync();
        var czlonek = await api.AddMemberAsync(factory, owner, (await api.GetJsonAsync("/api/v1/me/firmy", owner)).EnumerateArray().First().GetProperty("tenantId").GetGuid(), "Accountant");

        (await api.StatusOfAsync(HttpMethod.Get, $"{Rodo}/moje-dane", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        var moje = await api.GetJsonAsync($"{Rodo}/moje-dane", czlonek.AccessToken);
        var tekst = moje.ToString();
        moje.GetProperty("dane").GetProperty("konto").GetProperty("email").GetString().ShouldBe(czlonek.Email);
        tekst.ShouldNotContain("password_hash");
        tekst.ShouldNotContain("security_stamp");

        using var bezPotwierdzenia = await api.PostAsync($"{Rodo}/konto/anonimizuj", new { potwierdzam = false }, czlonek.AccessToken);
        bezPotwierdzenia.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var jedyny = await api.PostAsync($"{Rodo}/konto/anonimizuj", new { potwierdzam = true }, owner);
        jedyny.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await jedyny.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("rodo.jedyny_wlasciciel");

        using var anon = await api.PostAsync($"{Rodo}/konto/anonimizuj", new { potwierdzam = true }, czlonek.AccessToken);
        anon.StatusCode.ShouldBe(HttpStatusCode.OK, await anon.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var login = await api.PostAsync("/api/v1/auth/login", new { email = czlonek.Email, password = "x" });
        login.StatusCode.ShouldNotBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", owner)).ShouldBe(HttpStatusCode.OK);
        (await api.GetJsonAsync("/api/v1/czlonkowie", owner)).ToString().ShouldNotContain(czlonek.Email);
    }

    [Fact]
    public async Task Usuniecie_firmy_domyslnie_nie_usuwa_fizycznie_bez_skonfigurowanej_retencji()
    {
        var (api, owner, tenantId, viewer) = await SetupAsync();
        await ZalacznikiTestData.CreateKontrahentAsync(api, owner);

        (await api.StatusOfAsync(HttpMethod.Post, $"{Rodo}/usuniecie-firmy", viewer, new { potwierdzam = true })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Rodo}/usuniecie-firmy", string.Empty, new { potwierdzam = true })).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Rodo}/usuniecie-firmy", owner, new { potwierdzam = false })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Rodo}/usuniecie-firmy", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Rodo}/usuniecie-firmy", owner, new { potwierdzam = true })).ShouldBe(HttpStatusCode.Accepted);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Rodo}/usuniecie-firmy", owner, new { potwierdzam = true })).ShouldBe(HttpStatusCode.Conflict);
        (await api.GetJsonAsync($"{Rodo}/usuniecie-firmy", owner)).GetProperty("tryb").GetString().ShouldBe("PoOkresieRetencji");

        var (_, usuniete) = await factory.Services.GetRequiredService<RetencjaRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        usuniete.ShouldBe(0);
        (await CountAsync("SELECT count(*) FROM kontrahenci WHERE tenant_id = @t", tenantId)).ShouldBe(1);

        (await api.StatusOfAsync(HttpMethod.Delete, $"{Rodo}/usuniecie-firmy", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await CountAsync("SELECT count(*) FROM tenants WHERE id = @t AND status = 'Aktywny'", tenantId)).ShouldBe(1);
    }

    [Fact]
    public async Task Usuniecie_firmy_po_okresie_retencji_czysci_dane_mimo_append_only_i_zostawia_inne_firmy()
    {
        using var skonfigurowana = factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Backup:Usuwanie:RetencjaLat"] = "0",
        })));
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (tenantId, owner) = await api.CreateFirmAsync(login.AccessToken, "Do usuniecia");
        var (inna, innyToken) = await api.CreateFirmAsync(login.AccessToken, "Zostaje");
        var kontrahent = await ZalacznikiTestData.CreateKontrahentAsync(api, owner);
        await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, ZalacznikiTestData.Pdf());
        await ZalacznikiTestData.CreateKontrahentAsync(api, innyToken, "Inny", "5260250274");
        (await CountAsync("SELECT count(*) FROM audit_entries WHERE tenant_id = @t", tenantId)).ShouldBeGreaterThan(0);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Rodo}/usuniecie-firmy", owner, new { potwierdzam = true })).ShouldBe(HttpStatusCode.Accepted);

        var (_, usuniete) = await skonfigurowana.Services.GetRequiredService<RetencjaRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        usuniete.ShouldBeGreaterThanOrEqualTo(1);

        foreach (var tabela in new[] { "kontrahenci", "zalaczniki", "zalaczniki_wersje", "audit_entries", "czlonkostwa", "role", "firmy" })
        {
            (await CountAsync($"SELECT count(*) FROM {tabela} WHERE tenant_id = @t", tenantId)).ShouldBe(0, tabela);
        }

        (await CountAsync("SELECT count(*) FROM tenants WHERE id = @t AND status = 'Usuniety'", tenantId)).ShouldBe(1);
        (await CountAsync("SELECT count(*) FROM kontrahenci WHERE tenant_id = @t", inna)).ShouldBe(1);
        (await CountAsync("SELECT count(*) FROM audit_entries WHERE tenant_id = @t", inna)).ShouldBeGreaterThan(0);
    }
}
