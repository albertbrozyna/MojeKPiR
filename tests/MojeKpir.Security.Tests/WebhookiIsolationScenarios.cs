using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class WebhookIsolation : ITenantIsolationScenario
{
    public string Name => "webhooki";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}webhooki/{{id:guid}}",
        $"{Routes.Prefix}webhooki/{{id:guid}}/rotacja-sekretu",
        $"{Routes.Prefix}webhooki/{{id:guid}}/ping",
        $"{Routes.Prefix}webhooki/{{id:guid}}/dostawy",
        $"{Routes.Prefix}webhooki/{{id:guid}}/dostawy/{{dostawaId:guid}}/ponow",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/webhooki"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var body = new { nazwa = "Cudzy", url = $"https://{ApiFactory.WebhookTestHost}/x", typyZdarzen = new List<string> { "kontrahenci.created.v1" }, aktywna = true };
        using var response = await context.Api.PostAsync("/api/v1/webhooki", body, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("subskrypcja").GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/webhooki/{id}"),
        new(HttpMethod.Put, $"/api/v1/webhooki/{id}", new { nazwa = "X", url = $"https://{ApiFactory.WebhookTestHost}/x", typyZdarzen = new List<string> { "kontrahenci.created.v1" }, aktywna = true }),
        new(HttpMethod.Delete, $"/api/v1/webhooki/{id}"),
        new(HttpMethod.Post, $"/api/v1/webhooki/{id}/rotacja-sekretu"),
        new(HttpMethod.Post, $"/api/v1/webhooki/{id}/ping"),
        new(HttpMethod.Get, $"/api/v1/webhooki/{id}/dostawy"),
        new(HttpMethod.Post, $"/api/v1/webhooki/{id}/dostawy/{Guid.CreateVersion7()}/ponow"),
    ];
}
