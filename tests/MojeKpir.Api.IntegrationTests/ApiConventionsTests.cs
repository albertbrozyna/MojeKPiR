using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Api.Endpoints;
using MojeKpir.Domain.SharedKernel.Results;
using Results = Microsoft.AspNetCore.Http.Results;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class ApiConventionsTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ApiConventionsTests(ApiFactory factory) => _factory = factory;

    public sealed record EchoDto(decimal Amount, string Name);

    public sealed class TestEndpoints : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("__t/{kind}", (string kind) => (kind switch
            {
                "validation" => Error.Validation("t.v", "bad", new Dictionary<string, string[]> { ["name"] = ["req"] }),
                "unauthorized" => Error.Unauthorized("t.u", "x"),
                "forbidden" => Error.Forbidden("t.f", "x"),
                "notfound" => Error.NotFound("t.n", "x"),
                "conflict" => Error.Conflict("t.c", "x"),
                "rule" => Error.BusinessRule("t.r", "x"),
                _ => Error.Failure("t.x", "tajny-szczegol"),
            }).ToProblem());
            app.MapPost("__t/echo", (EchoDto dto) => Results.Ok(dto));
        }
    }

    private HttpClient Client() =>
        _factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddTransient<IEndpoint, TestEndpoints>())).CreateClient();

    [Theory]
    [InlineData("validation", HttpStatusCode.BadRequest)]
    [InlineData("unauthorized", HttpStatusCode.Unauthorized)]
    [InlineData("forbidden", HttpStatusCode.Forbidden)]
    [InlineData("notfound", HttpStatusCode.NotFound)]
    [InlineData("conflict", HttpStatusCode.Conflict)]
    [InlineData("rule", HttpStatusCode.UnprocessableEntity)]
    [InlineData("failure", HttpStatusCode.InternalServerError)]
    public async Task ErrorType_maps_to_status_and_code(string kind, HttpStatusCode expected)
    {
        var response = await Client().GetAsync(new Uri($"/api/v1/__t/{kind}", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(expected);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        body.ShouldContain("\"code\"");
        body.ShouldNotContain("tajny-szczegol");
    }

    [Fact]
    public async Task Validation_problem_contains_errors()
    {
        var response = await Client().GetAsync(new Uri("/api/v1/__t/validation", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var doc = JsonDocument.Parse(body);
        doc.RootElement.GetProperty("errors").GetProperty("name")[0].GetString().ShouldBe("req");
    }

    [Fact]
    public async Task Unknown_json_member_is_rejected()
    {
        using var content = new StringContent("""{"amount":"1.00","name":"a","isAdmin":true}""", Encoding.UTF8, "application/json");
        var response = await Client().PostAsync(new Uri("/api/v1/__t/echo", UriKind.Relative), content, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Amounts_roundtrip_as_strings_and_numbers_are_rejected()
    {
        var client = Client();
        using var ok = new StringContent("""{"amount":"12.50","name":"a"}""", Encoding.UTF8, "application/json");
        var response = await client.PostAsync(new Uri("/api/v1/__t/echo", UriKind.Relative), ok, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("\"amount\":\"12.50\"");

        foreach (var bad in new[] { """{"amount":12.5,"name":"a"}""", """{"amount":"1e3","name":"a"}""", """{"amount":"1,000.5","name":"a"}""" })
        {
            using var content = new StringContent(bad, Encoding.UTF8, "application/json");
            (await client.PostAsync(new Uri("/api/v1/__t/echo", UriKind.Relative), content, TestContext.Current.CancellationToken))
                .StatusCode.ShouldBe(HttpStatusCode.BadRequest, bad);
        }
    }

    [Fact]
    public async Task Version_is_required_in_path()
    {
        var response = await Client().GetAsync(new Uri("/api/__t/validation", UriKind.Relative), TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
