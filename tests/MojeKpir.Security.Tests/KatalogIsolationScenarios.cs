using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class KatalogIsolation : ITenantIsolationScenario
{
    private static readonly object Dane = new { kod = "OBCY-1", nazwa = "Cudza pozycja", rodzaj = "towar", jednostka = "szt", cenaNetto = "10", waluta = "PLN" };

    public string Name => "katalog";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}katalog/{{id:guid}}",
        $"{Routes.Prefix}katalog/{{id:guid}}/archiwizuj",
        $"{Routes.Prefix}katalog/{{id:guid}}/przywroc",
        $"{Routes.Prefix}katalog/{{id:guid}}/historia",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/katalog", "/api/v1/katalog?zarchiwizowane=true", "/api/v1/katalog/na-fakture"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/katalog", Dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/katalog/{id}"),
        new(HttpMethod.Put, $"/api/v1/katalog/{id}", Dane),
        new(HttpMethod.Post, $"/api/v1/katalog/{id}/archiwizuj"),
        new(HttpMethod.Post, $"/api/v1/katalog/{id}/przywroc"),
        new(HttpMethod.Get, $"/api/v1/katalog/{id}/historia"),
        new(HttpMethod.Get, $"/api/v1/katalog/metadane-formularza?id={id}"),
    ];
}
