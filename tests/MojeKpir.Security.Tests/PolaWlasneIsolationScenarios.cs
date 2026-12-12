using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class DefinicjaPolaIsolation : ITenantIsolationScenario
{
    public string Name => "pola-wlasne-definicje";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}pola-wlasne/definicje/{{id:guid}}",
        $"{Routes.Prefix}pola-wlasne/definicje/{{id:guid}}/archiwizuj",
        $"{Routes.Prefix}pola-wlasne/definicje/{{id:guid}}/przywroc",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/pola-wlasne/definicje"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var dane = new { typEncji = "kontrahent", klucz = "cudze", etykieta = "Cudze", typ = "text", wymagane = false, wrazliwe = false, przeszukiwalne = false };
        using var response = await context.Api.PostAsync("/api/v1/pola-wlasne/definicje", dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/pola-wlasne/definicje/{id}"),
        new(HttpMethod.Put, $"/api/v1/pola-wlasne/definicje/{id}", new { etykieta = "X", wymagane = false, przeszukiwalne = false }),
        new(HttpMethod.Post, $"/api/v1/pola-wlasne/definicje/{id}/archiwizuj"),
        new(HttpMethod.Post, $"/api/v1/pola-wlasne/definicje/{id}/przywroc"),
    ];
}
