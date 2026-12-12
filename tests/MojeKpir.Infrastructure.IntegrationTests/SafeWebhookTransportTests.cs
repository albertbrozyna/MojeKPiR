using System.Net;
using MojeKpir.Infrastructure.Akcje;

namespace MojeKpir.Infrastructure.IntegrationTests;

/// <summary>Ochrona SSRF/DNS rebinding transportu webhooków — bez sieci: resolver jest podstawiony.</summary>
public sealed class SafeWebhookTransportTests
{
    private static readonly Dictionary<string, string> Naglowki = [];

    [Fact]
    public void Wybor_adresu_wymaga_ze_wszystkie_wyniki_dns_sa_publiczne()
    {
        SafeWebhookTransport.SelectPublicAddress([IPAddress.Parse("8.8.8.8")]).ToString().ShouldBe("8.8.8.8");
        Should.Throw<WebhookBlockedException>(() => SafeWebhookTransport.SelectPublicAddress([IPAddress.Parse("8.8.8.8"), IPAddress.Parse("10.0.0.5")]));
        Should.Throw<WebhookBlockedException>(() => SafeWebhookTransport.SelectPublicAddress([IPAddress.Loopback]));
        Should.Throw<WebhookBlockedException>(() => SafeWebhookTransport.SelectPublicAddress([]));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("10.0.0.1")]
    [InlineData("::1")]
    public async Task Host_rozwiazujacy_sie_na_adres_niepubliczny_nie_jest_laczony(string ip)
    {
        using var transport = new SafeWebhookTransport((_, _) => Task.FromResult(new[] { IPAddress.Parse(ip) }));

        var ex = await Should.ThrowAsync<HttpRequestException>(() =>
            transport.PostAsync(new Uri("https://hooks.example.com/x"), "{}", Naglowki, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        ex.InnerException.ShouldBeOfType<WebhookBlockedException>();
    }

    [Fact]
    public async Task Resolver_jest_wolany_przy_kazdym_polaczeniu_a_nie_raz_na_zawsze()
    {
        var wywolania = 0;
        using var transport = new SafeWebhookTransport((_, _) =>
        {
            wywolania++;
            return Task.FromResult(new[] { IPAddress.Parse("10.0.0.1") });
        });

        for (var i = 0; i < 2; i++)
        {
            await Should.ThrowAsync<HttpRequestException>(() =>
                transport.PostAsync(new Uri("https://hooks.example.com/x"), "{}", Naglowki, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        }

        wywolania.ShouldBe(2);
    }
}
