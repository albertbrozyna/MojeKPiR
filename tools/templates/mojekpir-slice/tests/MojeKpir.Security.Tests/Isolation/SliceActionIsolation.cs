using MojeKpir.Testing;

namespace MojeKpir.Security.Tests.Isolation;

/// <summary>
/// Scenariusz izolacji slice'a SliceAction (wygenerowany): uzupełnij <see cref="SeedAsync"/> o założenie zasobu w firmie B.
/// Test kompletności wymaga scenariusza dla każdego endpointu z identyfikatorem zasobu; harness wykrywa scenariusze przez refleksję.
/// </summary>
internal sealed class SliceActionIsolation : ITenantIsolationScenario
{
    public string Name => "slice-resource";

    public IReadOnlyCollection<string> CoveredRoutes => ["api/v{version:apiVersion}/slice/route"];

    public IReadOnlyList<string> ListPathsForLeakCheck => [];

    public Task<Guid> SeedAsync(IsolationContext context) =>
        throw new NotImplementedException("Załóż zasób w firmie B (context.TokenB) i zwróć jego identyfikator.");

    public IReadOnlyList<IsolationRequest> Requests(Guid resourceId) => [new(new HttpMethod("HTTPMETHOD"), $"/api/v1/{"slice/route".Replace("{id:guid}", resourceId.ToString(), StringComparison.Ordinal)}")];
}
