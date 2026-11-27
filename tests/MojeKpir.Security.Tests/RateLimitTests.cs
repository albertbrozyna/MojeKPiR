using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Credential stuffing / zalewanie skrzynki: limity per IP i per konto (429).</summary>
public sealed class RateLimitTests
{
    private sealed class LimitedFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:AuthPermitPerMinute"] = "1000",
                ["RateLimiting:IdentityPermitPerMinute"] = "3",
            }));
        }
    }

    [Fact]
    public async Task Logowanie_na_to_samo_konto_jest_limitowane_niezaleznie_od_poprawnosci_hasla()
    {
        await using var factory = new LimitedFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 5; i++)
        {
            using var response = await client.PostAsJsonAsync(
                new Uri("/api/v1/auth/login", UriKind.Relative), new { email = "ofiara@example.test", password = "zle haslo zle haslo" }, TestContext.Current.CancellationToken);
            statuses.Add(response.StatusCode);
        }

        statuses.Take(3).ShouldAllBe(s => s == HttpStatusCode.Unauthorized);
        statuses.Skip(3).ShouldAllBe(s => s == HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Limit_per_IP_dla_auth_zwraca_429()
    {
        await using var factory = new StrictIpFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 4; i++)
        {
            using var response = await client.PostAsJsonAsync(
                new Uri("/api/v1/auth/forgot-password", UriKind.Relative), new { email = $"u{i}@example.test" }, TestContext.Current.CancellationToken);
            statuses.Add(response.StatusCode);
        }

        statuses.Take(2).ShouldAllBe(s => s == HttpStatusCode.Accepted);
        statuses.Skip(2).ShouldAllBe(s => s == HttpStatusCode.TooManyRequests);
    }

    private sealed class StrictIpFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:AuthPermitPerMinute"] = "2",
            }));
        }
    }
}
