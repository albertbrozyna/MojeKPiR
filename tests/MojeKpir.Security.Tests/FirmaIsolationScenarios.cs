using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class FirmaRachunekIsolation : ITenantIsolationScenario
{
    public string Name => "firma-rachunki";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}firma/rachunki/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/firma/rachunki"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874" }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Put, $"/api/v1/firma/rachunki/{id}", new { nazwaBanku = "x", domyslny = true, rachunekVat = false }),
        new(HttpMethod.Delete, $"/api/v1/firma/rachunki/{id}"),
    ];
}

internal sealed class FirmaUlgaIsolation : ITenantIsolationScenario
{
    public string Name => "firma-ulgi";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}firma/ulgi/{{id:guid}}/zakoncz"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/firma/ulgi"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/firma/ulgi", new { rodzaj = "UlgaNaStart", od = "2026-01-01" }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Post, $"/api/v1/firma/ulgi/{id}/zakoncz", new { @do = "2026-12-31" }),
    ];
}

internal sealed class KontrahentIsolation : ITenantIsolationScenario
{
    public string Name => "kontrahenci";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}kontrahenci/{{id:guid}}",
        $"{Routes.Prefix}kontrahenci/{{id:guid}}/archiwizuj",
        $"{Routes.Prefix}kontrahenci/{{id:guid}}/przywroc",
        $"{Routes.Prefix}kontrahenci/{{id:guid}}/historia",
        $"{Routes.Prefix}kontrahenci/{{id:guid}}/rachunki",
        $"{Routes.Prefix}kontrahenci/{{id:guid}}/rachunki/{{rachunekId:guid}}",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kontrahenci"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var dane = new { rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "5260250274", nazwa = "Cudzy", kraj = "PL", dostawca = true, odbiorca = false };
        using var response = await context.Api.PostAsync("/api/v1/kontrahenci", dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/kontrahenci/{id}"),
        new(HttpMethod.Put, $"/api/v1/kontrahenci/{id}", new { rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "5260250274", nazwa = "X", kraj = "PL", dostawca = true, odbiorca = false }),
        new(HttpMethod.Post, $"/api/v1/kontrahenci/{id}/archiwizuj"),
        new(HttpMethod.Post, $"/api/v1/kontrahenci/{id}/przywroc"),
        new(HttpMethod.Get, $"/api/v1/kontrahenci/{id}/historia"),
        new(HttpMethod.Post, $"/api/v1/kontrahenci/{id}/rachunki", new { numer = "PL61109010140000071219812874" }),
        new(HttpMethod.Delete, $"/api/v1/kontrahenci/{id}/rachunki/{Guid.CreateVersion7()}"),
    ];
}

internal sealed class SeriaNumeracjiIsolation : ITenantIsolationScenario
{
    private static readonly string[] TypFv = ["FV"];

    public string Name => "serie-numeracji";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}serie-numeracji/{{id:guid}}",
        $"{Routes.Prefix}serie-numeracji/{{id:guid}}/dezaktywuj",
        $"{Routes.Prefix}serie-numeracji/{{id:guid}}/nastepny-numer",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/serie-numeracji"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var dane = new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" };
        using var response = await context.Api.PostAsync("/api/v1/serie-numeracji", dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Put, $"/api/v1/serie-numeracji/{id}", new { kod = "FV", nazwa = "X", typyDokumentow = TypFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }),
        new(HttpMethod.Post, $"/api/v1/serie-numeracji/{id}/dezaktywuj"),
        new(HttpMethod.Get, $"/api/v1/serie-numeracji/{id}/nastepny-numer"),
    ];
}
