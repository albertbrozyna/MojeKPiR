using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class BackupIsolation : ITenantIsolationScenario
{
    public string Name => "kopie-zapasowe";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}kopie-zapasowe/{{id:guid}}",
        $"{Routes.Prefix}kopie-zapasowe/{{id:guid}}/plik",
        $"{Routes.Prefix}kopie-zapasowe/przywrocenia/{{id:guid}}",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kopie-zapasowe"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = "bardzo-dlugie-haslo-testowe-1" }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{id}"),
        new(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{id}/plik"),
        new(HttpMethod.Get, $"/api/v1/kopie-zapasowe/przywrocenia/{id}"),
    ];
}

internal sealed class RodoIsolation : ITenantIsolationScenario
{
    public string Name => "rodo";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}rodo/kontrahenci/{{id:guid}}/dane",
        $"{Routes.Prefix}rodo/kontrahenci/{{id:guid}}/anonimizuj",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kontrahenci"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var kontrahent = new { rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "5260250274", nazwa = "Cudzy RODO", kraj = "PL", dostawca = true, odbiorca = false };
        using var response = await context.Api.PostAsync("/api/v1/kontrahenci", kontrahent, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/rodo/kontrahenci/{id}/dane"),
        new(HttpMethod.Post, $"/api/v1/rodo/kontrahenci/{id}/anonimizuj"),
    ];
}
