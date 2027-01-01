using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class ZalacznikIsolation : ITenantIsolationScenario
{
    public string Name => "zalaczniki";

    // POST .../wersje przyjmuje wyłącznie multipart (harness wysyła JSON) — izolację tej trasy sprawdza ZalacznikiTests.
    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}zalaczniki/{{id:guid}}",
        $"{Routes.Prefix}zalaczniki/{{id:guid}}/karta",
        $"{Routes.Prefix}zalaczniki/{{id:guid}}/tresc",
        $"{Routes.Prefix}zalaczniki/{{id:guid}}/wersje",
        $"{Routes.Prefix}zalaczniki/{{id:guid}}/przywroc",
        $"{Routes.Prefix}zalaczniki/{{id:guid}}/retencja",
        $"{Routes.Prefix}zalaczniki/{{id:guid}}/wersje/{{nr:int}}/tresc",
        $"{Routes.Prefix}zalaczniki/{{id:guid}}/tagi",
        $"{Routes.Prefix}zalaczniki/{{id:guid}}/skanuj",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/zalaczniki"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var kontrahent = new { rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "5260250274", nazwa = "Cudzy", kraj = "PL", dostawca = true, odbiorca = false };
        using var utworzony = await context.Api.PostAsync("/api/v1/kontrahenci", kontrahent, context.TokenB);
        utworzony.StatusCode.ShouldBe(HttpStatusCode.Created);
        var kontrahentId = JsonDocument.Parse(await utworzony.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("kontrahent"), "wlascicielTyp");
        form.Add(new StringContent(kontrahentId.ToString()), "wlascicielId");
        var plik = new ByteArrayContent([.. "%PDF-1.7\n"u8, .. new byte[64]]);
        plik.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(plik, "plik", "cudzy.pdf");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/zalaczniki") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.TokenB);
        using var response = await context.Api.Client.SendAsync(request, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/zalaczniki/{id}"),
        new(HttpMethod.Get, $"/api/v1/zalaczniki/{id}/karta"),
        new(HttpMethod.Get, $"/api/v1/zalaczniki/{id}/tresc"),
        new(HttpMethod.Get, $"/api/v1/zalaczniki/{id}/tresc?wersja=1"),
        new(HttpMethod.Delete, $"/api/v1/zalaczniki/{id}"),
        new(HttpMethod.Post, $"/api/v1/zalaczniki/{id}/przywroc"),
        new(HttpMethod.Put, $"/api/v1/zalaczniki/{id}/retencja", new { retencjaDo = "2099-01-01" }),
        new(HttpMethod.Get, $"/api/v1/zalaczniki/{id}/wersje"),
        new(HttpMethod.Get, $"/api/v1/zalaczniki/{id}/wersje/1/tresc"),
        new(HttpMethod.Put, $"/api/v1/zalaczniki/{id}/tagi", new { tagi = new List<string> { "cudzy" }, opis = "cudzy" }),
        new(HttpMethod.Post, $"/api/v1/zalaczniki/{id}/skanuj"),
    ];
}
