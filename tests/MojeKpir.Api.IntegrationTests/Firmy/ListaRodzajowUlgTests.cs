using System.Net;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.Firmy;

/// <summary>Testy endpointu słownika rodzajów ulg: authz (401/403) i ścieżka szczęśliwa (brak parametrów, brak walidacji).</summary>
public sealed class ListaRodzajowUlgTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static HttpMethod Method => new("GET");

    private static string Path(Guid id) => $"/api/v1/{"firma/ulgi/rodzaje".Replace("{id:guid}", id.ToString(), StringComparison.Ordinal)}";

    [Fact]
    public async Task Bez_tokenu_zwraca_401()
    {
        var api = new AuthApi(factory);

        (await api.StatusOfAsync(Method, Path(Guid.CreateVersion7()), string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Bez_wymaganego_uprawnienia_zwraca_403()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);
        var member = await api.AddMemberWithoutPermissionsAsync(factory, ownerToken, tenantId);

        (await api.StatusOfAsync(Method, Path(Guid.CreateVersion7()), member.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Token_bez_wybranej_firmy_zwraca_403()
    {
        var api = new AuthApi(factory);
        var user = await api.RegisterAndLoginAsync();

        (await api.StatusOfAsync(Method, Path(Guid.CreateVersion7()), user.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Wlasciciel_dostaje_slownik_rodzajow_ulg()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);

        var json = await api.GetJsonAsync(Path(Guid.Empty), token);

        json.EnumerateArray().Select(e => e.GetProperty("kod").GetString()).ShouldContain("UlgaNaStart");
    }
}
