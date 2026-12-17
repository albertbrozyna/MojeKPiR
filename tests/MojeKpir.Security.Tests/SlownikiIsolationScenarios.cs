using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Słownik własny firmy B nie jest dostępny (ani nie zdradza istnienia) dla firmy A — operacje po identyfikatorze słownika.</summary>
internal sealed class SlownikiIsolation : ITenantIsolationScenario
{
    private static readonly string[] KodyA = ["a"];

    public string Name => "slowniki";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}slowniki/{{id:guid}}",
        $"{Routes.Prefix}slowniki/{{id:guid}}/dezaktywuj",
        $"{Routes.Prefix}slowniki/{{id:guid}}/aktywuj",
        $"{Routes.Prefix}slowniki/{{id:guid}}/historia",
        $"{Routes.Prefix}slowniki/{{id:guid}}/pozycje",
        $"{Routes.Prefix}slowniki/{{id:guid}}/pozycje/{{kodPozycji}}",
        $"{Routes.Prefix}slowniki/{{id:guid}}/pozycje/{{kodPozycji}}/dezaktywuj",
        $"{Routes.Prefix}slowniki/{{id:guid}}/pozycje/{{kodPozycji}}/aktywuj",
        $"{Routes.Prefix}slowniki/{{id:guid}}/kolejnosc",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/slowniki", "/api/v1/slowniki?aktywne=false"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/slowniki", new { kod = "obcy-" + Guid.CreateVersion7().ToString("N")[..8], nazwa = "Cudzy" }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        using var pozycja = await context.Api.PostAsync($"/api/v1/slowniki/{id}/pozycje", new { kod = "a", etykieta = "A" }, context.TokenB);
        pozycja.StatusCode.ShouldBe(HttpStatusCode.OK);
        return id;
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/slowniki/{id}"),
        new(HttpMethod.Put, $"/api/v1/slowniki/{id}", new { nazwa = "Przejęty" }),
        new(HttpMethod.Post, $"/api/v1/slowniki/{id}/dezaktywuj"),
        new(HttpMethod.Post, $"/api/v1/slowniki/{id}/aktywuj"),
        new(HttpMethod.Get, $"/api/v1/slowniki/{id}/historia"),
        new(HttpMethod.Post, $"/api/v1/slowniki/{id}/pozycje", new { kod = "b", etykieta = "B" }),
        new(HttpMethod.Put, $"/api/v1/slowniki/{id}/pozycje/a", new { etykieta = "X" }),
        new(HttpMethod.Post, $"/api/v1/slowniki/{id}/pozycje/a/dezaktywuj"),
        new(HttpMethod.Post, $"/api/v1/slowniki/{id}/pozycje/a/aktywuj"),
        new(HttpMethod.Put, $"/api/v1/slowniki/{id}/kolejnosc", new { kody = KodyA }),
        new(HttpMethod.Get, $"/api/v1/slowniki/metadane-formularza?id={id}"),
    ];
}

/// <summary>Pozycje słownika po kodzie: kod słownika firmy B (zakładany jako <c>iz-{id:N}</c>) nie jest widoczny w firmie A — 404 jak dla nieistniejącego.</summary>
internal sealed class SlownikiPoKodzieIsolation : ITenantIsolationScenario
{
    public string Name => "slowniki-po-kodzie";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}slowniki/{{kod}}/pozycje"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/slowniki"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var klucz = Guid.CreateVersion7();
        using var response = await context.Api.PostAsync("/api/v1/slowniki", new { kod = $"iz-{klucz:N}", nazwa = "Cudzy" }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return klucz;
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/slowniki/iz-{id:N}/pozycje"),
        new(HttpMethod.Get, $"/api/v1/slowniki/iz-{id:N}/pozycje?wszystkie=true"),
    ];
}
