using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 07b-2: zatwierdzony spis z natury firmy B jest dla firmy A nieodróżnialny od nieistniejącego (odczyt, zmiana, usunięcie, zatwierdzenie, otwarcie, wpis do księgi).</summary>
internal sealed class KpirSpisIsolation : ITenantIsolationScenario
{
    private static readonly object Dane = new
    {
        przyczyna = "koniec_roku",
        dataSpisu = "2025-12-31",
        wlasciciel = "Jan Kowalski",
        pozycje = new object[] { new { opis = "Śruba M8", jednostkaMiary = "szt.", ilosc = "10", cena = "12.50", metodaWyceny = "cena_zakupu_lub_nabycia" } },
    };

    public string Name => "kpir-spis";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}kpir/spisy/{{id:guid}}",
        $"{Routes.Prefix}kpir/spisy/{{id:guid}}/zatwierdz",
        $"{Routes.Prefix}kpir/spisy/{{id:guid}}/otworz",
        $"{Routes.Prefix}kpir/spisy/{{id:guid}}/akcje",
        $"{Routes.Prefix}kpir/spisy/{{id:guid}}/wpisz-do-ksiegi",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kpir/spisy?rok=2025", "/api/v1/kpir/dochod?rok=2025"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/kpir/spisy", Dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        using var zatwierdz = await context.Api.PostAsync($"/api/v1/kpir/spisy/{id}/zatwierdz", new { dataZakonczenia = "2025-12-31", dataWyceny = "2026-01-01" }, context.TokenB);
        zatwierdz.StatusCode.ShouldBe(HttpStatusCode.OK, await zatwierdz.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return id;
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/kpir/spisy/{id}"),
        new(HttpMethod.Get, $"/api/v1/kpir/spisy/{id}/akcje"),
        new(HttpMethod.Put, $"/api/v1/kpir/spisy/{id}", Dane),
        new(HttpMethod.Delete, $"/api/v1/kpir/spisy/{id}"),
        new(HttpMethod.Post, $"/api/v1/kpir/spisy/{id}/zatwierdz", new { dataZakonczenia = "2025-12-31", dataWyceny = "2026-01-01" }),
        new(HttpMethod.Post, $"/api/v1/kpir/spisy/{id}/otworz"),
        new(HttpMethod.Post, $"/api/v1/kpir/spisy/{id}/wpisz-do-ksiegi"),
    ];
}
