using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 14a: limity dla kosztownych endpointów (upload, eksport raportu, uruchomienie akcji/webhooka) oraz partycjonowanie globalnego limitu per użytkownik.</summary>
public sealed class HardeningRateLimitTests
{
    private sealed class LimitedFactory(int heavy, int global) : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:HeavyPermitPerMinute"] = heavy.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["RateLimiting:DefaultPermitPerMinute"] = global.ToString(System.Globalization.CultureInfo.InvariantCulture),
            }));
        }
    }

    [Theory]
    [InlineData("/api/v1/zalaczniki")]
    [InlineData("/api/v1/zalaczniki/00000000-0000-0000-0000-000000000001/wersje")]
    [InlineData("/api/v1/raporty/x/eksport?format=csv")]
    [InlineData("/api/v1/raporty/x/wykonaj")]
    [InlineData("/api/v1/akcje/wlasne/00000000-0000-0000-0000-000000000001/uruchom")]
    public async Task Kosztowne_endpointy_maja_wlasny_limit(string path)
    {
        await using var factory = new LimitedFactory(heavy: 2, global: 1000);
        await factory.InitializeAsync();
        using var client = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            using var response = await client.PostAsync(new Uri(path, UriKind.Relative), content: null, TestContext.Current.CancellationToken);
            statuses.Add(response.StatusCode);
        }

        statuses.Take(2).ShouldAllBe(s => s == HttpStatusCode.Unauthorized);
        statuses.Skip(2).ShouldAllBe(s => s == HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Globalny_limit_jest_per_uzytkownik_a_nie_wspolny_dla_adresu_IP()
    {
        await using var factory = new LimitedFactory(heavy: 100, global: 12);
        await factory.InitializeAsync();
        var api = new AuthApi(factory);
        var a = await api.RegisterAndLoginAsync();
        var b = await api.RegisterAndLoginAsync();

        var okA = 0;
        for (var i = 0; i < 20; i++)
        {
            using var response = await api.SendAsync(HttpMethod.Get, "/api/v1/account", bearer: a.AccessToken);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                break;
            }

            okA++;
        }

        okA.ShouldBe(12);
        (await api.AccountStatusAsync(b.AccessToken)).ShouldBe(HttpStatusCode.OK);
    }
}
