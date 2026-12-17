using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 07b-1: ewidencja sprzedaży firmy B jest dla firmy A nieodróżnialna od nieistniejącej (odczyt, akcje, zmiana, usunięcie, wpis do księgi).</summary>
internal sealed class KpirEwidencjaSprzedazyIsolation : ITenantIsolationScenario
{
    private static readonly object Dane = new
    {
        rodzaj = "ZestawienieSprzedazy",
        rok = 2026,
        miesiac = 2,
        pozycje = new object[] { new { rodzaj = "sprzedaz_nieudokumentowana_faktura", data = "2026-02-03", kwota = "100.00" } },
    };

    public string Name => "kpir-ewidencja-sprzedazy";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}kpir/ewidencje/{{id:guid}}",
        $"{Routes.Prefix}kpir/ewidencje/{{id:guid}}/akcje",
        $"{Routes.Prefix}kpir/ewidencje/{{id:guid}}/wpisz-do-ksiegi",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kpir/ewidencje?rok=2026"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/kpir/ewidencje", Dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/kpir/ewidencje/{id}"),
        new(HttpMethod.Get, $"/api/v1/kpir/ewidencje/{id}/akcje"),
        new(HttpMethod.Put, $"/api/v1/kpir/ewidencje/{id}", Dane),
        new(HttpMethod.Delete, $"/api/v1/kpir/ewidencje/{id}"),
        new(HttpMethod.Post, $"/api/v1/kpir/ewidencje/{id}/wpisz-do-ksiegi"),
    ];
}

/// <summary>Etap 07b-1: pozycja ewidencji faktur kasowych firmy B jest dla firmy A nieodróżnialna od nieistniejącej.</summary>
internal sealed class KpirFakturaKasowaIsolation : ITenantIsolationScenario
{
    private static readonly object Dane = new { dataWystawienia = "2026-01-15", numer = "FV/1/2026", kwotaNaleznosci = "1230.00", uregulowania = Array.Empty<object>() };

    public string Name => "kpir-faktura-kasowa";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}kpir/faktury-kasowe/{{id:guid}}",
        $"{Routes.Prefix}kpir/faktury-kasowe/{{id:guid}}/akcje",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kpir/faktury-kasowe?rok=2026"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/kpir/faktury-kasowe", Dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/kpir/faktury-kasowe/{id}"),
        new(HttpMethod.Get, $"/api/v1/kpir/faktury-kasowe/{id}/akcje"),
        new(HttpMethod.Put, $"/api/v1/kpir/faktury-kasowe/{id}", Dane),
        new(HttpMethod.Delete, $"/api/v1/kpir/faktury-kasowe/{id}"),
    ];
}
