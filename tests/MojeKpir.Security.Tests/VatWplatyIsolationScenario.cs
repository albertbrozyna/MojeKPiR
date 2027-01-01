using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Wpłata VAT firmy B jest dla firmy A nieodróżnialna od nieistniejącej.</summary>
internal sealed class VatWplatyIsolation : ITenantIsolationScenario
{
    public string Name => "vat-wplaty";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}vat/wplaty/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/vat/wplaty"];

    public Task<Guid> SeedAsync(IsolationContext context) =>
        ZusSeed.UtworzAsync(context, "/api/v1/vat/wplaty", new { data = "2020-01-20", okres = "2019-12", kwota = "10.00" });

    public IReadOnlyList<IsolationRequest> Requests(Guid id) => [new(HttpMethod.Delete, $"/api/v1/vat/wplaty/{id}")];
}
