using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 16a: zapis ewidencji przychodów firmy B jest dla firmy A nieodróżnialny od nieistniejącego.</summary>
internal sealed class EwidencjaPrzychodowIsolation : ITenantIsolationScenario
{
    private const string Url = "/api/v1/ewidencja-przychodow";

    private static readonly object Dane = new { dataPrzychodu = "2026-01-05", numerDowodu = "IZO/1", kwoty = new Dictionary<string, string> { ["12"] = "10.00" } };

    public string Name => "ewidencja-przychodow";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}ewidencja-przychodow/{{id:guid}}", $"{Routes.Prefix}ewidencja-przychodow/{{id:guid}}/storno"];

    public IReadOnlyList<string> ListPathsForLeakCheck => [$"{Url}?rok=2026"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        await SprawdzAsync(await context.Api.SendAsync(HttpMethod.Put, "/api/v1/firma", new { nip = "5260250274", nazwaPelna = "Firma B", dataRozpoczeciaEwidencji = "2026-01-01" }, context.TokenB), HttpStatusCode.OK);
        await SprawdzAsync(
            await context.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", new { odDnia = "2026-01-01", wartosc = "Ryczalt" }, context.TokenB), HttpStatusCode.OK);
        return (await SprawdzAsync(await context.Api.PostAsync(Url, Dane, context.TokenB), HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"{Url}/{id}"),
        new(HttpMethod.Put, $"{Url}/{id}", Dane),
        new(HttpMethod.Delete, $"{Url}/{id}"),
        new(HttpMethod.Post, $"{Url}/{id}/storno", new { data = "2026-01-05", uzasadnienie = "Test" }),
    ];

    private static async Task<JsonElement> SprawdzAsync(HttpResponseMessage odpowiedz, HttpStatusCode oczekiwany)
    {
        using (odpowiedz)
        {
            odpowiedz.StatusCode.ShouldBe(oczekiwany, await odpowiedz.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            return await odpowiedz.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        }
    }
}
