using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Komunikaty o awariach KSeF (06c-2): zapis działa także przy wyłączonej wysyłce, więc izolację sprawdza wspólny harness.</summary>
public sealed class KomunikatyKsefIsolationScenario : ITenantIsolationScenario
{
    private const string Lista = "/api/v1/ksef/offline/komunikaty";

    public string Name => "Komunikaty KSeF";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}ksef/offline/komunikaty/{{id:guid}}",
        $"{Routes.Prefix}ksef/offline/komunikaty/{{id:guid}}/zakoncz",
        $"{Routes.Prefix}ksef/offline/komunikaty/{{id:guid}}/uniewaznij",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => [Lista];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync(Lista, new { rodzaj = "Niedostepnosc", od = "2025-06-02", podstawa = "Komunikat testowy" }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid resourceId) =>
    [
        new(HttpMethod.Get, $"{Lista}/{resourceId}"),
        new(HttpMethod.Post, $"{Lista}/{resourceId}/zakoncz", new { @do = "2025-06-03" }),
        new(HttpMethod.Post, $"{Lista}/{resourceId}/uniewaznij"),
    ];
}
