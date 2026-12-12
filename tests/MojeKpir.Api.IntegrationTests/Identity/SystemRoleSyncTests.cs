using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Tenancy.Jobs;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.Identity;

public sealed class SystemRoleSyncTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private sealed class ExtraProvider : IPermissionProvider
    {
        public string Modul => "Raporty";

        public IEnumerable<PermissionDefinition> Permissions =>
        [
            new("zestawienia", "odczyt", "Podgląd zestawień"),
            new("zestawienia", "eksport", "Eksport zestawień", PermissionTags.TylkoWlasciciel),
        ];
    }

    [Fact]
    public async Task Nowe_uprawnienia_modulu_trafiaja_do_rol_systemowych_ale_nie_do_wlasnych()
    {
        var api = new AuthApi(factory);
        var user = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(user.AccessToken);
        using var custom = await api.PostAsync("/api/v1/role", new { nazwa = "Własna", uprawnienia = new List<string> { "role.odczyt" } }, token);
        var customId = (await custom.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();

        var extended = new PermissionCatalog([.. factory.Services.GetServices<IPermissionProvider>(), new ExtraProvider()]);
        var synchronizer = new SystemRoleSynchronizer(
            factory.Services.GetRequiredService<IServiceScopeFactory>(), extended, factory.Services.GetServices<IRoleTemplate>());
        (await synchronizer.SyncAsync(TestContext.Current.CancellationToken)).ShouldBeGreaterThan(0);

        var roles = await api.GetJsonAsync("/api/v1/role", token);
        Rola(roles, "Owner").ShouldContain("zestawienia.eksport");
        Rola(roles, "Viewer").ShouldContain("zestawienia.odczyt");
        Rola(roles, "Accountant").ShouldNotContain("zestawienia.eksport");
        var customRole = await api.GetJsonAsync($"/api/v1/role/{customId}", token);
        customRole.GetProperty("uprawnienia").EnumerateArray().Select(e => e.GetString()).ShouldBe(["role.odczyt"]);
        (await synchronizer.SyncAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
    }

    private static IEnumerable<string?> Rola(JsonElement roles, string code) =>
        roles.EnumerateArray().Single(r => r.GetProperty("kodSzablonu").GetString() == code)
            .GetProperty("uprawnienia").EnumerateArray().Select(e => e.GetString());
}
