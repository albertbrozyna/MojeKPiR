using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Step-up dla łączenia/odłączania biura (ADR-063). Osobna fabryka, bo test przesuwa zegar.</summary>
public sealed class BiuroStepUpTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Linkowanie_i_odwolywanie_wymaga_swiezego_step_upu()
    {
        var api = new AuthApi(factory);
        var operatorLogin = await api.RegisterAndLoginAsync();
        using var create = await api.PostAsync("/api/v1/biuro", new { nazwa = "Biuro" }, operatorLogin.AccessToken);
        var biuroId = (await BiuroWorld.JsonAsync(create, HttpStatusCode.Created)).GetProperty("id").GetGuid();

        var klientLogin = await api.RegisterAndLoginAsync();
        var (tenantId, _) = await api.CreateFirmAsync(klientLogin.AccessToken, "Klient");

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(11));
        using var r1 = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = operatorLogin.RefreshToken });
        var operatorToken = (await AuthApi.ReadTokensAsync(r1)).AccessToken;
        using var r2 = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = klientLogin.RefreshToken });
        var klientToken = await api.SwitchAsync((await AuthApi.ReadTokensAsync(r2)).AccessToken, tenantId);

        using var request = await api.PostAsync($"/api/v1/biuro/{biuroId}/powiazania", new { tenantId }, operatorToken);
        request.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await request.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("auth.step_up_wymagany");
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/dostep-biura/powiazania", klientToken, new { biuroId, rolaIds = Array.Empty<Guid>() })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/dostep-biura/powiazania/{Guid.CreateVersion7()}/odwolaj", klientToken)).ShouldBe(HttpStatusCode.Forbidden);
    }
}
