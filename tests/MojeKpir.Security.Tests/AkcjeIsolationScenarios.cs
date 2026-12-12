using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class DostosowanieAkcjiIsolation : ITenantIsolationScenario
{
    public string Name => "akcje-dostosowania";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}akcje/dostosowania/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/akcje/dostosowania"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var body = new { zakres = "firma", typZasobu = "kontrahent", kodAkcji = "edytuj", dane = new { ukryta = true } };
        using var response = await context.Api.PostAsync("/api/v1/akcje/dostosowania", body, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Put, $"/api/v1/akcje/dostosowania/{id}", new { ukryta = false }),
        new(HttpMethod.Delete, $"/api/v1/akcje/dostosowania/{id}"),
    ];
}

internal sealed class AkcjaWlasnaIsolation : ITenantIsolationScenario
{
    public string Name => "akcje-wlasne";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}akcje/wlasne/{{id:guid}}",
        $"{Routes.Prefix}akcje/wlasne/{{id:guid}}/rotacja-sekretu",
        $"{Routes.Prefix}akcje/wlasne/{{id:guid}}/uruchom",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/akcje/wlasne"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var body = new
        {
            typZasobu = "kontrahent", kod = "wlasna.cudza", etykieta = "Cudza", typHandlera = "webhook",
            konfiguracja = new Dictionary<string, string> { ["url"] = $"https://{ApiFactory.WebhookTestHost}/x" },
        };
        using var response = await context.Api.PostAsync("/api/v1/akcje/wlasne", body, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("akcja").GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/akcje/wlasne/{id}"),
        new(HttpMethod.Put, $"/api/v1/akcje/wlasne/{id}", new { typZasobu = "kontrahent", kod = "wlasna.cudza", etykieta = "X", typHandlera = "webhook", konfiguracja = new Dictionary<string, string> { ["url"] = $"https://{ApiFactory.WebhookTestHost}/x" } }),
        new(HttpMethod.Delete, $"/api/v1/akcje/wlasne/{id}"),
        new(HttpMethod.Post, $"/api/v1/akcje/wlasne/{id}/rotacja-sekretu"),
        new(HttpMethod.Post, $"/api/v1/akcje/wlasne/{id}/uruchom"),
    ];
}
