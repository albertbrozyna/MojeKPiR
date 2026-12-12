using System.Text.Json.Nodes;
using MojeKpir.Mcp.Abstractions;
using MojeKpir.Mcp.Api;
using MojeKpir.Mcp.Catalog;

namespace MojeKpir.Mcp.Tools;

/// <summary>Pomocniki narzędzi ręcznych: budowa schematów i mapowanie odpowiedzi API na wynik narzędzia.</summary>
internal static class ToolSupport
{
    public static JsonObject Schema(IEnumerable<(string Name, string Type, string Description)> properties, params string[] required)
    {
        var props = new JsonObject();
        foreach (var (name, type, description) in properties)
        {
            props[name] = new JsonObject { ["type"] = type, ["description"] = description };
        }

        var schema = new JsonObject { ["type"] = "object", ["properties"] = props, ["additionalProperties"] = false };
        if (required.Length > 0)
        {
            schema["required"] = new JsonArray(required.Select(name => (JsonNode)name).ToArray());
        }

        return schema;
    }

    public static McpToolResult FromResponse(ApiResponse response) =>
        response.IsSuccess
            ? McpToolResult.Ok(string.IsNullOrWhiteSpace(response.Text) ? "OK (brak treści odpowiedzi)." : response.Text, response.Status)
            : McpToolResult.Error($"HTTP {response.Status}\n{response.Text}{ApiErrorHints.Describe(response.Status, response.Text)}", response.Status);
}
