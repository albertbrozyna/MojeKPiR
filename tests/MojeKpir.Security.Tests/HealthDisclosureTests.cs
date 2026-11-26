using System.Net;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Information Disclosure (THREAT-MODEL): sondy zdrowia nie ujawniają szczegółów poza Development.</summary>
public sealed class HealthDisclosureTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Sonda_ZwracaWylacznieStatus(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        body.ShouldBeOneOf("Healthy", "Degraded", "Unhealthy");
    }
}
