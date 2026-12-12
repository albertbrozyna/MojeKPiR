using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using MojeKpir.Mcp.Abstractions;
using MojeKpir.Mcp.Api;
using MojeKpir.Mcp.Configuration;
using MojeKpir.Mcp.Hosting;
using MojeKpir.Mcp.Safety;
using MojeKpir.Testing;

namespace MojeKpir.Mcp.Tests;

/// <summary>
/// MCP nie daje dodatkowych uprawnień: wywołania idą przez publiczne REST API prawdziwego hosta (PostgreSQL, RLS, authz),
/// więc brak tokena, zła rola i obcy tenant kończą się tak samo jak przy bezpośrednim wywołaniu API.
/// </summary>
public sealed class ApiAuthorizationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private sealed class StaticCredential(string? bearer) : IApiCredentialProvider
    {
        public (string Header, string Value)? GetCredential() => bearer is null ? null : ("Authorization", "Bearer " + bearer);
    }

    private McpToolInvoker Invoker(string? bearer, bool allowWrite)
    {
        var options = new McpOptions { AllowWrite = allowWrite };
        var api = new MojeKpirApiClient(factory.CreateClient(), new StaticCredential(bearer));
        return new McpToolInvoker(
            McpTestHost.Registry(options),
            new McpToolContext(api, options, TimeProvider.System),
            new SlidingWindowRateLimiter(0, TimeProvider.System),
            NullLogger<McpToolInvoker>.Instance);
    }

    private async Task<(string Owner, string Viewer, string Other)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna firma");
        return (token, viewer.AccessToken, otherToken);
    }

    private static string Contractor(string name) => new System.Text.Json.Nodes.JsonObject
    {
        ["body"] = new System.Text.Json.Nodes.JsonObject
        {
            ["rodzaj"] = "firma",
            ["rodzajIdentyfikatora"] = "nip",
            ["identyfikator"] = "5260250274",
            ["nazwa"] = name,
            ["kraj"] = "PL",
            ["dostawca"] = true,
            ["odbiorca"] = false,
            ["domyslnyTerminPlatnosciDni"] = 14,
        },
    }.ToJsonString();

    [Fact]
    public async Task BrakTokena_To401()
    {
        var result = await McpTestHost.CallAsync(Invoker(null, allowWrite: false), "get_kontrahenci");

        result.IsError.ShouldBeTrue();
        result.HttpStatus.ShouldBe(401);
    }

    [Fact]
    public async Task Viewer_CzytaAleNieZapisuje_To403ZeWskazowka()
    {
        var (_, viewer, _) = await SetupAsync();
        var invoker = Invoker(viewer, allowWrite: true);

        var read = await McpTestHost.CallAsync(invoker, "get_kontrahenci");
        var write = await McpTestHost.CallAsync(invoker, "post_kontrahenci", Contractor("ACME"));

        read.IsError.ShouldBeFalse();
        read.Text.ShouldStartWith("<untrusted-data");
        write.IsError.ShouldBeTrue();
        write.HttpStatus.ShouldBe(403);
        write.Text.ShouldContain("Wskazówka MCP");
    }

    [Fact]
    public async Task WalidacjaAPI_To400_aHappyPathZapisuIOdczytuDziala()
    {
        var (owner, _, _) = await SetupAsync();
        var invoker = Invoker(owner, allowWrite: true);

        var invalid = await McpTestHost.CallAsync(invoker, "post_kontrahenci", Contractor(string.Empty));
        var created = await McpTestHost.CallAsync(invoker, "post_kontrahenci", Contractor("ACME sp. z o.o."));

        invalid.HttpStatus.ShouldBe(400);
        created.IsError.ShouldBeFalse(created.Text);
        var id = ExtractId(created.Text);
        var read = await McpTestHost.CallAsync(invoker, "get_kontrahenci_by_id", $$"""{"id":"{{id}}"}""");
        read.Text.ShouldContain("ACME sp. z o.o.");
        read.Text.ShouldContain("_actions");
    }

    [Fact]
    public async Task ObcyTenant_To404_IniePojawiaSieNaLiscie()
    {
        var (owner, _, other) = await SetupAsync();
        var created = await McpTestHost.CallAsync(Invoker(owner, allowWrite: true), "post_kontrahenci", Contractor("Tajny kontrahent"));
        var id = ExtractId(created.Text);
        var foreign = Invoker(other, allowWrite: false);

        var read = await McpTestHost.CallAsync(foreign, "get_kontrahenci_by_id", $$"""{"id":"{{id}}"}""");
        var list = await McpTestHost.CallAsync(foreign, "get_kontrahenci");

        read.HttpStatus.ShouldBe(404);
        list.Text.ShouldNotContain("Tajny kontrahent");
    }

    [Fact]
    public async Task TrybOdczytu_NieZmieniaDanychMimoWaznegoTokenaWlasciciela()
    {
        var (owner, _, _) = await SetupAsync();

        var blocked = await McpTestHost.CallAsync(Invoker(owner, allowWrite: false), "post_kontrahenci", Contractor("Nie powinien powstać"));
        var list = await McpTestHost.CallAsync(Invoker(owner, allowWrite: false), "get_kontrahenci");

        blocked.IsError.ShouldBeTrue();
        blocked.HttpStatus.ShouldBeNull();
        list.Text.ShouldNotContain("Nie powinien powstać");
    }

    [Fact]
    public async Task DescribeApp_ZwracaKontekstIUprawnieniaPrawdziwegoAPI()
    {
        var (owner, _, _) = await SetupAsync();

        var result = await McpTestHost.CallAsync(Invoker(owner, allowWrite: false), "describe_app");

        result.IsError.ShouldBeFalse();
        result.Text.ShouldContain("kontrahenci.odczyt");
    }

    private static string ExtractId(string wrapped)
    {
        var start = wrapped.IndexOf('{', StringComparison.Ordinal);
        var end = wrapped.LastIndexOf('}');
        using var json = JsonDocument.Parse(wrapped[start..(end + 1)]);
        return json.RootElement.GetProperty("id").GetGuid().ToString("D");
    }
}
