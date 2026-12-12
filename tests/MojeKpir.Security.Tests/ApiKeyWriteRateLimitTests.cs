using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Zapisy kluczem API mają osobny, ostrzejszy limit per klucz (ADR-058); odczyty tym samym kluczem nie zużywają limitu zapisów.</summary>
public sealed class ApiKeyWriteRateLimitTests
{
    private sealed class LimitedFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:ApiKeyWritePermitPerMinute"] = "2" }));
        }
    }

    [Fact]
    public async Task Trzeci_zapis_kluczem_w_minucie_daje_429_a_odczyt_dziala()
    {
        await using var factory = new LimitedFactory();
        await factory.InitializeAsync();
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        using var create = await api.PostAsync("/api/v1/klucze-api", new { nazwa = "Agent", uprawnienia = new List<string> { "kontrahenci.edycja", "kontrahenci.odczyt" }, dniWaznosci = 30 }, token);
        var key = (await create.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("sekret").GetString()!;

        async Task<HttpStatusCode> SendAsync(HttpMethod method, string path, object? body = null)
        {
            using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
            request.Headers.Authorization = new AuthenticationHeaderValue("ApiKey", key);
            if (body is not null)
            {
                request.Content = JsonContent.Create(body);
            }

            using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
            return response.StatusCode;
        }

        var dane = new { rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "Limit", kraj = "PL", dostawca = false, odbiorca = true };
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            statuses.Add(await SendAsync(HttpMethod.Post, "/api/v1/kontrahenci", dane));
        }

        statuses.Take(2).ShouldAllBe(s => s == HttpStatusCode.Created);
        statuses[2].ShouldBe(HttpStatusCode.TooManyRequests);
        (await SendAsync(HttpMethod.Get, "/api/v1/kontrahenci")).ShouldBe(HttpStatusCode.OK);
    }
}
