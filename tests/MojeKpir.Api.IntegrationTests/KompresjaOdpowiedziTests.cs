using System.Net;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class KompresjaOdpowiedziTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Http_ZAcceptEncodingGzip_OdpowiedzJestKompresowana()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/health/live", UriKind.Relative));
        request.Headers.AcceptEncoding.ParseAdd("gzip");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.ShouldContain("gzip");
    }

    [Fact]
    public async Task Https_Domyslnie_NieKompresuje()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/health/live", UriKind.Relative));
        request.Headers.AcceptEncoding.ParseAdd("gzip");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        response.Content.Headers.ContentEncoding.ShouldBeEmpty();
    }
}
