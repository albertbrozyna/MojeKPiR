using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class RaportWlasnyIsolation : ITenantIsolationScenario
{
    private static readonly object Definicja = new { zrodlo = "kontrahenci", kolumny = new[] { new { pole = "nazwa" } } };

    public string Name => "raporty-wlasne";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}raporty/definicje/{{id:guid}}",
        $"{Routes.Prefix}raporty/definicje/{{id:guid}}/historia",
        $"{Routes.Prefix}raporty/definicje/{{id:guid}}/przywroc",
        $"{Routes.Prefix}raporty/definicje/{{id:guid}}/udostepnij",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/raporty/definicje", "/api/v1/raporty"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/raporty/definicje", new { zakres = "firma", nazwa = new { pl = "Cudzy" }, definicja = Definicja }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/raporty/definicje/{id}"),
        new(HttpMethod.Get, $"/api/v1/raporty/definicje/{id}/historia"),
        new(HttpMethod.Put, $"/api/v1/raporty/definicje/{id}", new { nazwa = new { pl = "x" }, definicja = Definicja, oczekiwanaWersja = 1 }),
        new(HttpMethod.Post, $"/api/v1/raporty/definicje/{id}/przywroc", new { numer = 1 }),
        new(HttpMethod.Post, $"/api/v1/raporty/definicje/{id}/udostepnij"),
        new(HttpMethod.Post, $"/api/v1/raporty/wlasny.{id:N}/wykonaj", new { parametry = new { } }),
        new(HttpMethod.Post, $"/api/v1/raporty/wlasny.{id:N}/eksport?format=csv", new { parametry = new { } }),
        new(HttpMethod.Delete, $"/api/v1/raporty/definicje/{id}"),
    ];
}
