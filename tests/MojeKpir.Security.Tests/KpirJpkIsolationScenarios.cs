using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 07c: plik JPK_PKPIR firmy B jest dla firmy A nieodróżnialny od nieistniejącego (odczyt, pobranie, walidacja, zatwierdzenie, oznaczenie wysłania).</summary>
internal sealed class KpirJpkIsolation : ITenantIsolationScenario
{
    public string Name => "kpir-jpk";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}kpir/jpk/{{id:guid}}",
        $"{Routes.Prefix}kpir/jpk/{{id:guid}}/plik",
        $"{Routes.Prefix}kpir/jpk/{{id:guid}}/walidacja",
        $"{Routes.Prefix}kpir/jpk/{{id:guid}}/akcje",
        $"{Routes.Prefix}kpir/jpk/{{id:guid}}/zatwierdz",
        $"{Routes.Prefix}kpir/jpk/{{id:guid}}/oznacz-wyslany",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kpir/jpk", "/api/v1/kpir/jpk?rodzaj=PKPIR&rok=2026"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var firma = await context.Api.SendAsync(HttpMethod.Put, "/api/v1/firma", new { nazwaPelna = "Firma B", nip = "5260250274" }, context.TokenB);
        firma.StatusCode.ShouldBe(HttpStatusCode.OK, await firma.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var wpis = await context.Api.PostAsync(
            "/api/v1/kpir/wpisy",
            new
            {
                dataZdarzenia = "2026-03-05",
                zbiorczy = true,
                teksty = new Dictionary<string, string> { ["opis_zdarzenia"] = "Sprzedaż" },
                kwoty = new Dictionary<string, string> { ["przychod_sprzedaz"] = "100.00" },
            },
            context.TokenB);
        wpis.StatusCode.ShouldBe(HttpStatusCode.Created, await wpis.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var wpisId = (await wpis.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        using var ksieguj = await context.Api.PostAsync("/api/v1/kpir/wpisy/zaksieguj", new { ids = new[] { wpisId } }, context.TokenB);
        ksieguj.StatusCode.ShouldBe(HttpStatusCode.OK, await ksieguj.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var jpk = await context.Api.PostAsync("/api/v1/kpir/jpk/pkpir", Zlecenie, context.TokenB);
        jpk.StatusCode.ShouldBe(HttpStatusCode.Created, await jpk.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await jpk.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("plik").GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/kpir/jpk/{id}"),
        new(HttpMethod.Get, $"/api/v1/kpir/jpk/{id}/plik"),
        new(HttpMethod.Get, $"/api/v1/kpir/jpk/{id}/walidacja"),
        new(HttpMethod.Get, $"/api/v1/kpir/jpk/{id}/akcje"),
        new(HttpMethod.Post, $"/api/v1/kpir/jpk/{id}/zatwierdz"),
        new(HttpMethod.Post, $"/api/v1/kpir/jpk/{id}/oznacz-wyslany", new { numerReferencyjny = "REF-1", dataWyslania = "2026-01-01" }),
    ];

    private static readonly object Zlecenie = new
    {
        celZlozenia = 0,
        dataOd = "2026-03-01",
        dataDo = "2026-03-31",
        podatnik = new { imiePierwsze = "Jan", nazwisko = "Kowalski", dataUrodzenia = "1980-05-10", kodUrzedu = "1471", kasowyPit = false },
    };
}
