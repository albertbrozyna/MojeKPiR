using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class SecurityHeadersTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/nie-istnieje")]
    [InlineData(ApiFactory.ThrowingEndpointPath)]
    public async Task Odpowiedz_ZawieraNaglowkiBezpieczenstwa(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Header(response, "X-Content-Type-Options").ShouldBe("nosniff");
        Header(response, "Referrer-Policy").ShouldBe("no-referrer");
        Header(response, "X-Frame-Options").ShouldBe("DENY");
        Header(response, "Permissions-Policy").ShouldNotBeNullOrWhiteSpace();
        var csp = Header(response, "Content-Security-Policy");
        csp.ShouldNotBeNull();
        csp.ShouldContain("default-src 'none'");
        csp.ShouldContain("frame-ancestors 'none'");
    }

    [Fact]
    public async Task Odpowiedz_NieZawieraNaglowkaServer()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        response.Headers.Contains("Server").ShouldBeFalse();
        response.Headers.Contains("X-Powered-By").ShouldBeFalse();
    }

    [Fact]
    public async Task DokumentacjaApi_PozaDevelopment_JestNiedostepna()
    {
        using var client = factory.CreateClient();

        using var openApi = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var scalar = await client.GetAsync(new Uri("/scalar", UriKind.Relative), TestContext.Current.CancellationToken);

        openApi.StatusCode.ShouldBe(System.Net.HttpStatusCode.NotFound);
        scalar.StatusCode.ShouldBe(System.Net.HttpStatusCode.NotFound);
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values)
            ? string.Join(", ", values)
            : null;
}
