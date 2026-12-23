using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 11a: rozrachunek firmy B jest dla firmy A nieodróżnialny od nieistniejącego.</summary>
internal sealed class RozrachunkiIsolation : ITenantIsolationScenario
{
    public string Name => "rozrachunki";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}rozrachunki/{{id:guid}}", $"{Routes.Prefix}rozrachunki/{{id:guid}}/anuluj"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/rozrachunki"];

    public Task<Guid> SeedAsync(IsolationContext context) => RozrachunkiDane.UtworzAsync(
        context, "/api/v1/rozrachunki", new { rodzaj = "Naleznosc", numer = "BO/OBCY", dataDokumentu = "2026-12-01", kwota = "100" });

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/rozrachunki/{id}"),
        new(HttpMethod.Post, $"/api/v1/rozrachunki/{id}/anuluj"),
    ];
}

/// <summary>Etap 11a: cudzej płatności nie można obejrzeć, przypisać ani anulować.</summary>
internal sealed class PlatnosciIsolation : ITenantIsolationScenario
{
    private const string Trasa = "platnosci/{id:guid}";

    public string Name => "platnosci";

    public IReadOnlyCollection<string> CoveredRoutes =>
        [$"{Routes.Prefix}{Trasa}", $"{Routes.Prefix}{Trasa}/alokacje", $"{Routes.Prefix}{Trasa}/alokacje/{{rozrachunekId:guid}}", $"{Routes.Prefix}{Trasa}/anuluj"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/platnosci"];

    public Task<Guid> SeedAsync(IsolationContext context) => RozrachunkiDane.UtworzAsync(
        context, "/api/v1/platnosci", new { kierunek = "Wplyw", data = "2020-01-02", kwota = "100", opis = "OBCA" });

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/platnosci/{id}"),
        new(HttpMethod.Post, $"/api/v1/platnosci/{id}/alokacje", new { rozrachunekId = id, kwota = "1" }),
        new(HttpMethod.Delete, $"/api/v1/platnosci/{id}/alokacje/{id}"),
        new(HttpMethod.Post, $"/api/v1/platnosci/{id}/anuluj", new { powod = "x" }),
    ];
}

internal static class RozrachunkiDane
{
    public static async Task<Guid> UtworzAsync(IsolationContext context, string url, object dane)
    {
        using var r = await context.Api.SendAsync(HttpMethod.Post, url, dane, context.TokenB);
        var tekst = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        r.IsSuccessStatusCode.ShouldBeTrue(tekst);
        return JsonDocument.Parse(tekst).RootElement.GetProperty("id").GetGuid();
    }
}
