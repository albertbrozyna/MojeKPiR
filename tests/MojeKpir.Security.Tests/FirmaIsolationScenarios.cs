using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class FirmaRachunekIsolation : ITenantIsolationScenario
{
    public string Name => "firma-rachunki";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}firma/rachunki/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/firma/rachunki"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874" }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Put, $"/api/v1/firma/rachunki/{id}", new { nazwaBanku = "x", domyslny = true, rachunekVat = false }),
        new(HttpMethod.Delete, $"/api/v1/firma/rachunki/{id}"),
    ];
}

internal sealed class FirmaUlgaIsolation : ITenantIsolationScenario
{
    public string Name => "firma-ulgi";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}firma/ulgi/{{id:guid}}/zakoncz"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/firma/ulgi"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/firma/ulgi", new { rodzaj = "UlgaNaStart", od = "2026-01-01" }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Post, $"/api/v1/firma/ulgi/{id}/zakoncz", new { @do = "2026-12-31" }),
    ];
}
