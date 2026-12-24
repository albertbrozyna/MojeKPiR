using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 04b: dowody sprawdzeń kontrahenta firmy B i samo ich zlecenie są dla firmy A nieodróżnialne od nieistniejących.</summary>
internal sealed class WeryfikacjeIsolation : ITenantIsolationScenario
{
    private const string Url = "/api/v1/kontrahenci";
    private const string Baza = $"{Routes.Prefix}kontrahenci/{{id:guid}}";

    private Guid _rachunek;

    public string Name => "kontrahenci-weryfikacje";

    public IReadOnlyCollection<string> CoveredRoutes =>
        [$"{Baza}/weryfikacje", $"{Baza}/weryfikacje/biala-lista", $"{Baza}/weryfikacje/vies", $"{Baza}/rachunki/{{rachunekId:guid}}/weryfikuj"];

    public IReadOnlyList<string> ListPathsForLeakCheck => [Url];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var id = await UtworzAsync(context, Url, new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "5252344078", nazwa = "Kontrahent B", kraj = "PL", dostawca = true, odbiorca = false,
        });
        _rachunek = await UtworzAsync(context, $"{Url}/{id}/rachunki", new { numer = "PL61109010140000071219812874" });
        return id;
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"{Url}/{id}/weryfikacje"),
        new(HttpMethod.Post, $"{Url}/{id}/weryfikacje/biala-lista", new { }),
        new(HttpMethod.Post, $"{Url}/{id}/weryfikacje/vies"),
        new(HttpMethod.Post, $"{Url}/{id}/rachunki/{_rachunek}/weryfikuj", new { }),
    ];

    private static async Task<Guid> UtworzAsync(IsolationContext context, string sciezka, object dane)
    {
        using var response = await context.Api.PostAsync(sciezka, dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }
}
