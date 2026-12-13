using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class UkladInterfejsuIsolation : ITenantIsolationScenario
{
    public string Name => "uklady-ui";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}uklady/{{id:guid}}",
        $"{Routes.Prefix}uklady/{{id:guid}}/historia",
        $"{Routes.Prefix}uklady/{{id:guid}}/aktywuj",
        $"{Routes.Prefix}uklady/{{id:guid}}/przywroc",
        $"{Routes.Prefix}uklady/{{id:guid}}/udostepnij-firmie",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/uklady"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var body = new { zasob = "kontrahent.formularz", zakres = "firma", nazwa = "Cudzy", aktywuj = true, uklad = new { wersjaSchematu = 1, pola = new object[] { new { klucz = "telefon", etykieta = "Cudzy telefon" } } } };
        using var response = await context.Api.PostAsync("/api/v1/uklady", body, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/uklady/{id}"),
        new(HttpMethod.Get, $"/api/v1/uklady/{id}/historia"),
        new(HttpMethod.Put, $"/api/v1/uklady/{id}", new { nazwa = "x", uklad = new { wersjaSchematu = 1 }, oczekiwanaWersja = 1 }),
        new(HttpMethod.Post, $"/api/v1/uklady/{id}/aktywuj"),
        new(HttpMethod.Post, $"/api/v1/uklady/{id}/przywroc", new { numer = 1 }),
        new(HttpMethod.Post, $"/api/v1/uklady/{id}/udostepnij-firmie", new { aktywuj = true }),
        new(HttpMethod.Delete, $"/api/v1/uklady/{id}"),
    ];
}
