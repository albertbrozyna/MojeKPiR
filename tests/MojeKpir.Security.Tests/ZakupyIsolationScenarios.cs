using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 05c: dokument zakupu firmy B jest dla firmy A nieodróżnialny od nieistniejącego.</summary>
internal sealed class ZakupyIsolation : ITenantIsolationScenario
{
    private static readonly object Dane = new
    {
        numerObcy = "OBCY/1/2026",
        dataWystawienia = "2026-12-18",
        dostawca = new { nazwa = "Dostawca", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
        pozycje = new object[] { new { opis = "Usługa", kategoria = "uslugi_obce", netto = "100.00", stawkaVat = "23" } },
    };

    public string Name => "zakupy";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}zakupy/{{id:guid}}",
        $"{Routes.Prefix}zakupy/{{id:guid}}/nie-duplikat",
        $"{Routes.Prefix}zakupy/{{id:guid}}/zatwierdz",
        $"{Routes.Prefix}zakupy/{{id:guid}}/anuluj",
        $"{Routes.Prefix}zakupy/{{id:guid}}/historia",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/zakupy"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/zakupy", Dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/zakupy/{id}"),
        new(HttpMethod.Get, $"/api/v1/zakupy/{id}/historia"),
        new(HttpMethod.Get, $"/api/v1/zakupy/metadane-formularza?id={id}"),
        new(HttpMethod.Put, $"/api/v1/zakupy/{id}", Dane),
        new(HttpMethod.Post, $"/api/v1/zakupy/{id}/nie-duplikat"),
        new(HttpMethod.Post, $"/api/v1/zakupy/{id}/zatwierdz"),
        new(HttpMethod.Post, $"/api/v1/zakupy/{id}/anuluj", new { powod = "Obca firma" }),
        new(HttpMethod.Delete, $"/api/v1/zakupy/{id}"),
        new(HttpMethod.Post, $"/api/v1/zakupy/przelicz?id={id}", Dane),
    ];
}

/// <summary>Etap 05c: kategoria kosztu firmy B jest niewidoczna i niezmienialna dla firmy A.</summary>
internal sealed class KategorieKosztowIsolation : ITenantIsolationScenario
{
    private static readonly object Dane = new { kod = "obca", nazwa = "Kategoria firmy B", poleKpir = "pozostale_wydatki", procentVat = "100", procentKup = "100" };

    public string Name => "kategorie-kosztow";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}kategorie-kosztow/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kategorie-kosztow"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/kategorie-kosztow", Dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Put, $"/api/v1/kategorie-kosztow/{id}", Dane),
        new(HttpMethod.Delete, $"/api/v1/kategorie-kosztow/{id}"),
    ];
}
