using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>
/// Rejestr ekranów i lista dodatków (ADR-069) w hoście bez pluginów: authz (brak tokena, brak uprawnień, brak firmy, nie-administrator), happy path.
/// Ekrany z prawdziwego dodatku (osobne DLL) testuje <c>MojeKpir.Plugins.Tests/DodatkiUiTests</c>.
/// </summary>
public sealed class DodatkiTests(DodatkiTests.DodatkiFactory factory) : IClassFixture<DodatkiTests.DodatkiFactory>
{
    private const string AdminEmail = "dodatki-root@example.test";

    public sealed class DodatkiFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Identity:BootstrapAdminEmail"] = AdminEmail,
            }));
        }
    }

    [Fact]
    public async Task Rejestr_ekranow_wymaga_uprawnienia_i_kontekstu_firmy()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany/x/y/metadane-listy", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);

        // Brak firmy w kontekście (konto bez firmy) → 403.
        var bezFirmy = await api.RegisterAndLoginAsync();
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany", bezFirmy.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        // Zła rola: członek bez uprawnień.
        var none = await api.AddMemberWithoutPermissionsAsync(factory, token, tenantId);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany", none.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany/x/y/metadane-formularza", none.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        // Happy path: host bez dodatków ma pusty rejestr; widz ma dodatki.odczyt; nieznany ekran → 404.
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        (await api.GetJsonAsync("/api/v1/dodatki/ekrany", token)).GetArrayLength().ShouldBe(0);
        (await api.GetJsonAsync("/api/v1/dodatki/ekrany", viewer.AccessToken)).GetArrayLength().ShouldBe(0);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany/brak/lista/metadane-listy", token)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany/brak/formularz/metadane-formularza", token)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Lista_dodatkow_tylko_dla_administratora_instancji()
    {
        var api = new AuthApi(factory);
        var admin = await api.RegisterAndLoginAsync(AdminEmail);
        var owner = await api.RegisterAndLoginAsync();
        var (_, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki", ownerToken)).ShouldBe(HttpStatusCode.Forbidden);

        var dto = await api.GetJsonAsync("/api/v1/dodatki", admin.AccessToken);
        dto.GetProperty("wersjaKontraktu").GetString().ShouldBe("1.1");
        dto.GetProperty("dodatki").GetArrayLength().ShouldBe(0);
        dto.GetProperty("odrzuconeEkrany").GetArrayLength().ShouldBe(0);
    }
}
