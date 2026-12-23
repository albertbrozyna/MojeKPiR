using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 09a: wpłaty i ustawienia ZUS firmy B są dla firmy A nieodróżnialne od nieistniejących.</summary>
internal sealed class ZusPlatnosciIsolation : ITenantIsolationScenario
{
    public string Name => "zus-platnosci";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}zus/platnosci/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/zus/platnosci"];

    public Task<Guid> SeedAsync(IsolationContext context) =>
        ZusSeed.UtworzAsync(context, "/api/v1/zus/platnosci", new { data = "2020-01-19", miesiac = "2020-01", kwota = "10.00", spoleczne = "10.00" });

    public IReadOnlyList<IsolationRequest> Requests(Guid id) => [new(HttpMethod.Delete, $"/api/v1/zus/platnosci/{id}")];
}

internal sealed class ZusUstawieniaIsolation : ITenantIsolationScenario
{
    public string Name => "zus-ustawienia";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}zus/ustawienia/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/zus/ustawienia"];

    public Task<Guid> SeedAsync(IsolationContext context) => ZusSeed.UtworzAsync(context, "/api/v1/zus/ustawienia", new { obowiazujeOd = "2026-01-01" });

    public IReadOnlyList<IsolationRequest> Requests(Guid id) => [new(HttpMethod.Delete, $"/api/v1/zus/ustawienia/{id}")];
}

internal static class ZusSeed
{
    public static async Task<Guid> UtworzAsync(IsolationContext context, string url, object body)
    {
        using var r = await context.Api.SendAsync(HttpMethod.Post, url, body, context.TokenB);
        var tekst = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        r.IsSuccessStatusCode.ShouldBeTrue($"{url}: {tekst}");
        return JsonDocument.Parse(tekst).RootElement.GetProperty("id").GetGuid();
    }
}
