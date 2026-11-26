using System.Net;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class OpenApiTests(OpenApiTests.DevelopmentApiFactory factory) : IClassFixture<OpenApiTests.DevelopmentApiFactory>
{
    [Fact]
    public async Task Development_PublikujeDokumentOpenApi()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("\"openapi\"");
    }

    [Fact]
    public async Task Development_UiScalarMaLuzniejszaPolitykeBezCsp()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/scalar", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Content-Security-Policy").ShouldBeFalse();
        response.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
    }

    public sealed class DevelopmentApiFactory : ApiFactory
    {
        protected override string HostEnvironment => "Development";
    }
}
