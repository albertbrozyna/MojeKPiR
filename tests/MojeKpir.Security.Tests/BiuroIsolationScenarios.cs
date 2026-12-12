using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Biuro cudzego użytkownika (ADR-063): nie-członek dostaje 404 nieodróżnialne od nieistniejącego biura na KAŻDEJ trasie biura.</summary>
internal sealed class BiuroIsolation : ITenantIsolationScenario
{
    private static readonly Guid[] Brak = [];

    public string Name => "biuro";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}biuro/{{biuroId:guid}}",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/czlonkowie",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/czlonkowie/{{userId:guid}}",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/zaproszenia",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/zaproszenia/{{zaproszenieId:guid}}",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/grupy",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/grupy/{{grupaId:guid}}",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/grupy/{{grupaId:guid}}/czlonkowie",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/powiazania",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/powiazania/{{powiazanieId:guid}}/akceptuj",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/powiazania/{{powiazanieId:guid}}/odwolaj",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/macierz",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/klienci",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/klienci/{{tenantId:guid}}/dostep",
        $"{Routes.Prefix}biuro/{{biuroId:guid}}/klienci/{{tenantId:guid}}/przelacz",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/biuro"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/biuro", new { nazwa = "Obce biuro" }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id)
    {
        var b = $"/api/v1/biuro/{id}";
        var other = Guid.Parse("00000000-0000-7000-8000-000000000001");
        return
        [
            new(HttpMethod.Get, b),
            new(HttpMethod.Put, b, new { nazwa = "Przejęte" }),
            new(HttpMethod.Get, $"{b}/czlonkowie"),
            new(HttpMethod.Put, $"{b}/czlonkowie/{other}", new { rola = "Operator", grupy = Brak, aktywny = true }),
            new(HttpMethod.Delete, $"{b}/czlonkowie/{other}"),
            new(HttpMethod.Get, $"{b}/zaproszenia"),
            new(HttpMethod.Post, $"{b}/zaproszenia", new { email = "obcy@example.test", rola = "Operator", grupy = Brak }),
            new(HttpMethod.Delete, $"{b}/zaproszenia/{other}"),
            new(HttpMethod.Get, $"{b}/grupy"),
            new(HttpMethod.Post, $"{b}/grupy", new { nazwa = "G", opis = (string?)null }),
            new(HttpMethod.Put, $"{b}/grupy/{other}", new { nazwa = "G", opis = (string?)null }),
            new(HttpMethod.Delete, $"{b}/grupy/{other}"),
            new(HttpMethod.Put, $"{b}/grupy/{other}/czlonkowie", new { userIds = Brak }),
            new(HttpMethod.Get, $"{b}/powiazania"),
            new(HttpMethod.Post, $"{b}/powiazania", new { tenantId = other }),
            new(HttpMethod.Post, $"{b}/powiazania/{other}/akceptuj"),
            new(HttpMethod.Post, $"{b}/powiazania/{other}/odwolaj"),
            new(HttpMethod.Get, $"{b}/macierz"),
            new(HttpMethod.Get, $"{b}/klienci"),
            new(HttpMethod.Put, $"{b}/klienci/{other}/dostep", new { wpisy = Array.Empty<object>() }),
            new(HttpMethod.Post, $"{b}/klienci/{other}/przelacz"),
        ];
    }
}

/// <summary>Powiązanie biuro↔firma widziane od strony firmy: właściciel INNEJ firmy dostaje 404 jak dla nieistniejącego powiązania.</summary>
internal sealed class DostepBiuraIsolation : ITenantIsolationScenario
{
    private static readonly Guid[] Jedna = [Guid.Parse("00000000-0000-7000-8000-000000000002")];

    public string Name => "dostep-biura";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}dostep-biura/powiazania/{{powiazanieId:guid}}/zatwierdz",
        $"{Routes.Prefix}dostep-biura/powiazania/{{powiazanieId:guid}}/role",
        $"{Routes.Prefix}dostep-biura/powiazania/{{powiazanieId:guid}}/odwolaj",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/dostep-biura/powiazania", "/api/v1/dostep-biura/dziennik"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var obcy = await context.Api.RegisterAndLoginAsync();
        using var office = await context.Api.PostAsync("/api/v1/biuro", new { nazwa = "Biuro obce" }, obcy.AccessToken);
        office.StatusCode.ShouldBe(HttpStatusCode.Created);
        var biuroId = (await office.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();

        var viewer = await context.Api.RoleIdAsync(context.TokenB, "Viewer");
        using var invite = await context.Api.PostAsync("/api/v1/dostep-biura/powiazania", new { biuroId, rolaIds = new[] { viewer } }, context.TokenB);
        invite.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await invite.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Post, $"/api/v1/dostep-biura/powiazania/{id}/zatwierdz", new { rolaIds = Jedna }),
        new(HttpMethod.Put, $"/api/v1/dostep-biura/powiazania/{id}/role", new { rolaIds = Jedna }),
        new(HttpMethod.Post, $"/api/v1/dostep-biura/powiazania/{id}/odwolaj"),
    ];
}
