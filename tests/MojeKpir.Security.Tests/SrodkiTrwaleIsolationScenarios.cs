using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 10a: środek trwały firmy B jest dla firmy A nieodróżnialny od nieistniejącego (karta, plan, zmiana, usunięcie, ulepszenie, likwidacja, sprzedaż).</summary>
internal sealed class SrodkiTrwaleIsolation : ITenantIsolationScenario
{
    private static readonly object Dane = new
    {
        rodzaj = "SrodekTrwaly",
        numerInwentarzowy = "ST/IZO/1",
        nazwa = "Laptop",
        symbolKst = "487",
        dataNabycia = "2026-01-01",
        dataPrzyjecia = "2026-01-01",
        dataWprowadzenia = "2026-01-01",
        wartoscPoczatkowa = "12000.00",
        metoda = "liniowa",
        stawkaWykazuProc = "30",
    };

    private static readonly object Zbycie = new { data = "2026-06-01", opis = "x" };

    public string Name => "srodki-trwale";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}srodki-trwale/{{id:guid}}",
        $"{Routes.Prefix}srodki-trwale/{{id:guid}}/plan",
        $"{Routes.Prefix}srodki-trwale/{{id:guid}}/zwieksz-wartosc",
        $"{Routes.Prefix}srodki-trwale/{{id:guid}}/likwidacja",
        $"{Routes.Prefix}srodki-trwale/{{id:guid}}/sprzedaz",
        $"{Routes.Prefix}srodki-trwale/{{id:guid}}/koszt-zbycia",
        $"{Routes.Prefix}srodki-trwale/{{id:guid}}/dane-ewidencji",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/srodki-trwale", "/api/v1/srodki-trwale/plan-amortyzacji?rok=2026"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/srodki-trwale", Dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/srodki-trwale/{id}"),
        new(HttpMethod.Get, $"/api/v1/srodki-trwale/{id}/plan"),
        new(HttpMethod.Put, $"/api/v1/srodki-trwale/{id}", Dane),
        new(HttpMethod.Delete, $"/api/v1/srodki-trwale/{id}"),
        new(HttpMethod.Post, $"/api/v1/srodki-trwale/{id}/zwieksz-wartosc", new { data = "2026-06-01", kwota = "10.00", opis = "x" }),
        new(HttpMethod.Post, $"/api/v1/srodki-trwale/{id}/likwidacja", Zbycie),
        new(HttpMethod.Post, $"/api/v1/srodki-trwale/{id}/sprzedaz", Zbycie),
        new(HttpMethod.Post, $"/api/v1/srodki-trwale/{id}/koszt-zbycia", new { potwierdzamWarunki = true }),
        new(HttpMethod.Put, $"/api/v1/srodki-trwale/{id}/dane-ewidencji", new { sposobNabycia = "FakturaVat" }),
    ];
}
