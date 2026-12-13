using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class OcrIsolation : ITenantIsolationScenario
{
    public string Name => "ocr";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}ocr/zadania/{{id:guid}}",
        $"{Routes.Prefix}ocr/zadania/{{id:guid}}/akceptuj",
        $"{Routes.Prefix}ocr/zadania/{{id:guid}}/odrzuc",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/ocr/zadania"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var kontrahent = new { rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "5260250274", nazwa = "Cudzy", kraj = "PL", dostawca = true, odbiorca = false };
        using var utworzony = await context.Api.PostAsync("/api/v1/kontrahenci", kontrahent, context.TokenB);
        utworzony.StatusCode.ShouldBe(HttpStatusCode.Created);
        var kontrahentId = JsonDocument.Parse(await utworzony.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("kontrahent"), "wlascicielTyp");
        form.Add(new StringContent(kontrahentId.ToString()), "wlascicielId");
        var plik = new ByteArrayContent(SyntheticDocuments.Pdf(SyntheticDocuments.InvoiceLines(seller: "Cudzy Sp. z o.o.")));
        plik.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(plik, "plik", "cudzy.pdf");
        using var upload = new HttpRequestMessage(HttpMethod.Post, "/api/v1/zalaczniki") { Content = form };
        upload.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.TokenB);
        using var uploaded = await context.Api.Client.SendAsync(upload, TestContext.Current.CancellationToken);
        uploaded.StatusCode.ShouldBe(HttpStatusCode.Created);
        var zalacznikId = JsonDocument.Parse(await uploaded.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();

        using var zadanie = await context.Api.PostAsync("/api/v1/ocr/zadania", new { zalacznikId }, context.TokenB);
        zadanie.StatusCode.ShouldBe(HttpStatusCode.Accepted, await zadanie.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await context.Factory.DrainOutboxAsync();
        return JsonDocument.Parse(await zadanie.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/ocr/zadania/{id}"),
        new(HttpMethod.Post, $"/api/v1/ocr/zadania/{id}/akceptuj", new { pola = new Dictionary<string, string?> { ["numerFaktury"] = "1" } }),
        new(HttpMethod.Post, $"/api/v1/ocr/zadania/{id}/odrzuc"),
    ];
}
