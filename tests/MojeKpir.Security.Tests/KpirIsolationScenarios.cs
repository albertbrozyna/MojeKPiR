using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 07a-1: zaksięgowany wpis KPiR firmy B jest dla firmy A nieodróżnialny od nieistniejącego.</summary>
internal sealed class KpirWpisIsolation : ITenantIsolationScenario
{
    private static readonly object Dane = new
    {
        dataZdarzenia = "2026-03-05",
        zbiorczy = false,
        teksty = new Dictionary<string, string> { ["numer_dowodu"] = "FV 9/2026", ["identyfikator_podatkowy"] = "5261040828", ["opis_zdarzenia"] = "Sprzedaż usług" },
        kwoty = new Dictionary<string, string> { ["przychod_sprzedaz"] = "100.00" },
    };

    private static readonly object Korekta = new
    {
        tresc = new { teksty = new Dictionary<string, string> { ["numer_dowodu"] = "FV 9/2026", ["identyfikator_podatkowy"] = "5261040828", ["opis_zdarzenia"] = "Sprzedaż usług IT" } },
        uzasadnienie = "Poprawa opisu",
    };

    private static readonly object Storno = new { data = "2026-03-20", uzasadnienie = "Błędny wpis" };

    public string Name => "kpir-wpis";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}kpir/wpisy/{{id:guid}}",
        $"{Routes.Prefix}kpir/wpisy/{{id:guid}}/wersje",
        $"{Routes.Prefix}kpir/wpisy/{{id:guid}}/korekta-tresci",
        $"{Routes.Prefix}kpir/wpisy/{{id:guid}}/storno",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kpir/wpisy?rok=2026", "/api/v1/kpir/podsumowanie?okres=2026-03"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/kpir/wpisy", Dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        using var zaksieguj = await context.Api.PostAsync("/api/v1/kpir/wpisy/zaksieguj", new { ids = new[] { id } }, context.TokenB);
        zaksieguj.StatusCode.ShouldBe(HttpStatusCode.OK, await zaksieguj.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return id;
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/kpir/wpisy/{id}"),
        new(HttpMethod.Put, $"/api/v1/kpir/wpisy/{id}", Dane),
        new(HttpMethod.Delete, $"/api/v1/kpir/wpisy/{id}"),
        new(HttpMethod.Get, $"/api/v1/kpir/wpisy/{id}/wersje"),
        new(HttpMethod.Post, $"/api/v1/kpir/wpisy/{id}/korekta-tresci", Korekta),
        new(HttpMethod.Post, $"/api/v1/kpir/wpisy/{id}/storno", Storno),
    ];
}
