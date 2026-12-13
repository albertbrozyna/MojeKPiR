using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class WymianaProfileIsolation : ITenantIsolationScenario
{
    public string Name => "wymiana-profile";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}wymiana/profile/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/wymiana/profile"];

    private static object Dane(string nazwa) => new { nazwa, encja = "kontrahenci", format = "csv", mapowanie = new Dictionary<string, string> { ["Firma"] = "nazwa" } };

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/wymiana/profile", Dane("Cudzy profil"), context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/wymiana/profile/{id}"),
        new(HttpMethod.Put, $"/api/v1/wymiana/profile/{id}", Dane("Przejęty")),
        new(HttpMethod.Delete, $"/api/v1/wymiana/profile/{id}"),
    ];
}

internal sealed class WymianaImportyIsolation : ITenantIsolationScenario
{
    public string Name => "wymiana-importy";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}wymiana/importy/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/wymiana/importy"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("kontrahenci"), "encja");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("Nazwa;NIP\nCudzy Sp.;5260250274\n")), "plik", "cudzy.csv");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/wymiana/import") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.TokenB);
        using var response = await context.Api.Client.SendAsync(request, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("import").GetProperty("id").GetGuid();
    }

    // Upload (POST /wymiana/import*) przyjmuje wyłącznie multipart — izolację danych (NIP w obcej firmie nie jest duplikatem) sprawdza WymianaTests.
    public IReadOnlyList<IsolationRequest> Requests(Guid id) => [new(HttpMethod.Get, $"/api/v1/wymiana/importy/{id}")];
}

internal sealed class WymianaEksportIsolation : ITenantIsolationScenario
{
    public string Name => "wymiana-eksport";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}wymiana/eksport/zadania/{{id:guid}}",
        $"{Routes.Prefix}wymiana/eksport/zadania/{{id:guid}}/plik",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/wymiana/eksport/zadania"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/wymiana/eksport/zadania", new { encja = "kontrahenci", format = "csv" }, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/wymiana/eksport/zadania/{id}"),
        new(HttpMethod.Get, $"/api/v1/wymiana/eksport/zadania/{id}/plik"),
        new(HttpMethod.Delete, $"/api/v1/wymiana/eksport/zadania/{id}"),
    ];
}
