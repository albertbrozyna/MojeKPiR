using System.IO.Pipelines;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using MojeKpir.Mcp.Api;
using MojeKpir.Mcp.Hosting;
using ModelContextProtocol.Server;

namespace MojeKpir.Mcp.Tests;

/// <summary>Test przez prawdziwy protokół MCP (SDK klient ↔ serwer w pamięci): lista narzędzi, wywołanie, bramka zapisu.</summary>
public sealed class ProtocolTests
{
    private static async Task<(McpClient Client, IAsyncDisposable Cleanup)> StartAsync(bool allowWrite, FakeApi api)
    {
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Mcp:AllowWrite"] = allowWrite ? "true" : "false" }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMcpServer()
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream())
            .AddMojeKpirMcpTools(configuration);
        services.AddSingleton<IMojeKpirApi>(api);
        var provider = services.BuildServiceProvider();
        var server = provider.GetRequiredService<McpServer>();
        var serverTask = server.RunAsync(TestContext.Current.CancellationToken);
        var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()),
            cancellationToken: TestContext.Current.CancellationToken);
        return (client, new Cleanup(client, provider, serverTask));
    }

    private sealed class Cleanup(McpClient client, ServiceProvider provider, Task serverTask) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await client.DisposeAsync();
            await provider.DisposeAsync();
            _ = serverTask;
        }
    }

    [Fact]
    public async Task TrybOdczytu_ListaNarzedziBezZapisow_aWywolanieDziala()
    {
        var api = new FakeApi(_ => FakeApi.Json(200, """{"items":[{"nazwa":"ACME"}]}"""));
        var (client, cleanup) = await StartAsync(allowWrite: false, api);
        await using var _ = cleanup;

        var tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var result = await client.CallToolAsync("get_kontrahenci", new Dictionary<string, object?> { ["q"] = "ACME" }, cancellationToken: TestContext.Current.CancellationToken);

        tools.Select(tool => tool.Name).ShouldContain("describe_app");
        tools.Select(tool => tool.Name).ShouldNotContain("post_kontrahenci");
        tools.Single(tool => tool.Name == "get_kontrahenci").ProtocolTool.Annotations!.ReadOnlyHint.ShouldBe(true);
        result.IsError.ShouldNotBe(true);
        result.Content.OfType<TextContentBlock>().Single().Text.ShouldContain("ACME");
        api.Calls.Single().Query!["q"].ShouldBe("ACME");
    }

    [Fact]
    public async Task TrybZapisu_NarzedziaDestrukcyjneMajaHintIWymagajaConfirm()
    {
        var api = new FakeApi();
        var (client, cleanup) = await StartAsync(allowWrite: true, api);
        await using var _ = cleanup;

        var tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var delete = tools.Single(tool => tool.Name == "delete_role_by_id");
        var result = await client.CallToolAsync(delete.Name, new Dictionary<string, object?> { ["id"] = Guid.CreateVersion7().ToString() }, cancellationToken: TestContext.Current.CancellationToken);

        delete.ProtocolTool.Annotations!.DestructiveHint.ShouldBe(true);
        result.IsError.ShouldBe(true);
        api.Calls.ShouldBeEmpty();
    }
}
