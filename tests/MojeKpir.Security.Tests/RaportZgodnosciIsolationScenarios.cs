using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class RaportZgodnosciIsolation : ITenantIsolationScenario
{
    private static readonly string[] Sekcje = ["audyt"];

    public string Name => "raport-zgodnosci";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}raport-zgodnosci/{{id:guid}}",
        $"{Routes.Prefix}raport-zgodnosci/{{id:guid}}/plik",
        $"{Routes.Prefix}raport-zgodnosci/{{id:guid}}/weryfikacja",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/raport-zgodnosci"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/raport-zgodnosci", new { od = "2026-01-01", @do = "2026-01-31", sekcje = Sekcje }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/raport-zgodnosci/{id}"),
        new(HttpMethod.Get, $"/api/v1/raport-zgodnosci/{id}/plik"),
        new(HttpMethod.Get, $"/api/v1/raport-zgodnosci/{id}/weryfikacja"),
    ];
}
