using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 11b-2: cudzej transakcji nie można obejrzeć, dopasować, pominąć ani zwolnić.</summary>
internal sealed class ParowanieIsolation : ITenantIsolationScenario
{
    private const string Trasa = "wyciagi/transakcje/{id:guid}";

    public string Name => "parowanie";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}{Trasa}", $"{Routes.Prefix}{Trasa}/propozycje", $"{Routes.Prefix}{Trasa}/akceptuj", $"{Routes.Prefix}{Trasa}/dopasuj", $"{Routes.Prefix}{Trasa}/ignoruj",
        $"{Routes.Prefix}{Trasa}/dopasowanie",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/wyciagi/transakcje"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        await new WyciagiIsolation().SeedAsync(context);
        var lista = await context.Api.GetJsonAsync("/api/v1/wyciagi/transakcje", context.TokenB);
        return lista.GetProperty("items").EnumerateArray().First().GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/wyciagi/transakcje/{id}"),
        new(HttpMethod.Get, $"/api/v1/wyciagi/transakcje/{id}/propozycje"),
        new(HttpMethod.Post, $"/api/v1/wyciagi/transakcje/{id}/akceptuj", new { klucz = "x" }),
        new(HttpMethod.Post, $"/api/v1/wyciagi/transakcje/{id}/dopasuj", new { cel = "rozrachunki" }),
        new(HttpMethod.Post, $"/api/v1/wyciagi/transakcje/{id}/ignoruj", new { powod = "x" }),
        new(HttpMethod.Delete, $"/api/v1/wyciagi/transakcje/{id}/dopasowanie"),
    ];
}
