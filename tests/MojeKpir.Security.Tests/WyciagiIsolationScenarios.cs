using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class WyciagiIsolation : ITenantIsolationScenario
{
    private const string IbanFirmy = "PL61109010140000071219812874";

    public string Name => "wyciagi";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}wyciagi/{{id:guid}}",
        $"{Routes.Prefix}wyciagi/{{id:guid}}/transakcje",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/wyciagi", "/api/v1/wyciagi/transakcje"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var rachunek = await context.Api.PostAsync("/api/v1/firma/rachunki", new { iban = IbanFirmy }, context.TokenB);
        rachunek.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rachunekId = (await rachunek.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();

        const string mt940 = ":20:X\n:25:PL61109010140000071219812874\n:60F:C261201PLN100,00\n:61:261202D10,00NTRFREF1\n:86:020?00Cudzy przelew?32Obcy\n:62F:C261202PLN90,00\n-";
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(rachunekId.ToString()), "rachunekId");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(mt940)), "plik", "cudzy.sta");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/wyciagi") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.TokenB);
        using var response = await context.Api.Client.SendAsync(request, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("import").GetProperty("id").GetGuid();
    }

    // Upload (POST /wyciagi, /wyciagi/podglad) przyjmuje wyłącznie multipart — obcy rachunek (404) sprawdza WyciagiTests.
    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/wyciagi/{id}"),
        new(HttpMethod.Get, $"/api/v1/wyciagi/{id}/transakcje"),
        new(HttpMethod.Delete, $"/api/v1/wyciagi/{id}"),
    ];
}

internal sealed class ProfileCsvIsolation : ITenantIsolationScenario
{
    public string Name => "wyciagi-profile-csv";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}wyciagi/profile-csv/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/wyciagi/profile-csv"];

    private static object Dane(string nazwa) => new
    {
        nazwa,
        mapowanie = new { separator = ";", kodowanie = "utf-8", formatDaty = "dd.MM.yyyy", separatorDziesietny = ",", kolumnaDataKsiegowania = "Data", kolumnaKwota = "Kwota" },
    };

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/wyciagi/profile-csv", Dane("Cudzy profil"), context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/wyciagi/profile-csv/{id}"),
        new(HttpMethod.Put, $"/api/v1/wyciagi/profile-csv/{id}", Dane("Przejęty")),
        new(HttpMethod.Delete, $"/api/v1/wyciagi/profile-csv/{id}"),
    ];
}
