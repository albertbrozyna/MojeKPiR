namespace MojeKpir.Testing;

/// <summary>Żądanie HTTP wykonywane przez użytkownika tenanta A na zasobie tenanta B.</summary>
public sealed record IsolationRequest(HttpMethod Method, string Path, object? Body = null);

/// <summary>Kontekst scenariusza izolacji: dwie firmy (A i B) z właścicielami; scenariusz zakłada zasoby w B.</summary>
public sealed class IsolationContext(AuthApi api, ApiFactory factory, string tokenA, string tokenB, Guid tenantA, Guid tenantB, Guid ownerBUserId)
{
    public AuthApi Api { get; } = api;

    public ApiFactory Factory { get; } = factory;

    public string TokenA { get; } = tokenA;

    public string TokenB { get; } = tokenB;

    public Guid TenantA { get; } = tenantA;

    public Guid TenantB { get; } = tenantB;

    public Guid OwnerBUserId { get; } = ownerBUserId;
}

/// <summary>
/// Scenariusz izolacji jednego zasobu (obowiązkowy dla każdego endpointu z identyfikatorem zasobu tenantowego — ADR-015, 02e).
/// Harness zakłada zasób w firmie B, a następnie jako użytkownik firmy A wykonuje <see cref="Requests"/> na prawdziwym id
/// i na nieistniejącym id: oba wyniki muszą być identyczne i mieć status 404 (brak wnioskowania o istnieniu).
/// </summary>
public interface ITenantIsolationScenario
{
    string Name { get; }

    /// <summary>Wzorce tras (np. <c>api/v{version:apiVersion}/role/{id:guid}</c>) pokryte przez scenariusz — test kompletności porównuje je z endpointami.</summary>
    IReadOnlyCollection<string> CoveredRoutes { get; }

    /// <summary>Zakłada zasób w firmie B i zwraca jego identyfikator.</summary>
    Task<Guid> SeedAsync(IsolationContext context);

    IReadOnlyList<IsolationRequest> Requests(Guid resourceId);

    /// <summary>Listy firmy A, w których identyfikator zasobu B nie może się pojawić.</summary>
    IReadOnlyList<string> ListPathsForLeakCheck { get; }
}
