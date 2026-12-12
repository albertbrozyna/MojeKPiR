using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using MojeKpir.Mcp.Abstractions;

namespace MojeKpir.Mcp.Hosting;

/// <summary>Adapter <see cref="IMcpTool"/> → narzędzie SDK MCP; całą logikę bezpieczeństwa wykonuje <see cref="McpToolInvoker"/>.</summary>
public sealed class McpServerToolAdapter : McpServerTool
{
    private readonly McpToolInvoker _invoker;

    public McpServerToolAdapter(McpToolDescriptor descriptor, McpToolInvoker invoker)
    {
        _invoker = invoker;
        ProtocolTool = new Tool
        {
            Name = descriptor.Name,
            Title = descriptor.Title,
            Description = descriptor.Description,
            InputSchema = JsonSerializer.SerializeToElement(descriptor.InputSchema),
            Annotations = new ToolAnnotations
            {
                Title = descriptor.Title,
                ReadOnlyHint = descriptor.Kind == McpToolKind.Read,
                DestructiveHint = descriptor.Kind == McpToolKind.Destructive,
                OpenWorldHint = false,
            },
        };
    }

    public override Tool ProtocolTool { get; }

    public override IReadOnlyList<object> Metadata { get; } = [];

    public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
    {
        var arguments = new JsonObject();
        foreach (var (key, value) in request.Params?.Arguments ?? new Dictionary<string, JsonElement>())
        {
            arguments[key] = JsonNode.Parse(value.GetRawText());
        }

        var result = await _invoker.InvokeAsync(ProtocolTool.Name, arguments, cancellationToken);
        return new CallToolResult
        {
            IsError = result.IsError,
            Content = [new TextContentBlock { Text = result.Text }],
        };
    }
}
