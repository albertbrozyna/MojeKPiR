using System.Net;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.SliceModule;

/// <summary>Testy endpointu SliceAction (wygenerowane): authz (401/403) działają od razu; ścieżkę szczęśliwą uzupełnij po implementacji handlera.</summary>
public sealed class SliceActionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static HttpMethod Method => new("HTTPMETHOD");

    private static string Path(Guid id) => $"/api/v1/{"slice/route".Replace("{id:guid}", id.ToString(), StringComparison.Ordinal)}";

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

    [Fact(Skip = "Zaimplementuj handler SliceAction i uzupełnij ścieżkę szczęśliwą oraz walidację (400)")]
    public void Sciezka_szczesliwa_i_walidacja()
    {
    }
}
