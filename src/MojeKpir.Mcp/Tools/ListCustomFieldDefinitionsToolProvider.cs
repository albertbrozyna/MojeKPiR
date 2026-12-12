using System.Text.Json.Nodes;
using MojeKpir.Mcp.Abstractions;

namespace MojeKpir.Mcp.Tools;

/// <summary>list_custom_field_definitions: definicje pól własnych (z typami), by agent wiedział, jakie pola dopisać do encji.</summary>
public sealed class ListCustomFieldDefinitionsToolProvider : IMcpToolProvider
{
    public IEnumerable<IMcpTool> GetTools(McpToolBuildContext context) => [new ListCustomFieldDefinitionsTool()];

    private sealed class ListCustomFieldDefinitionsTool : IMcpTool
    {
        public McpToolDescriptor Descriptor { get; } = new(
            "list_custom_field_definitions",
            "Definicje pól własnych",
            "Definicje pól własnych firmy (opcjonalnie dla jednej encji, np. kontrahent) oraz rejestr dostępnych typów pól. Użyj przed zapisem encji rozszerzalnej, aby znać klucze, typy i wymagalność pól własnych.",
            ToolSupport.Schema(
                [
                    ("typEncji", "string", "Kod typu encji, np. 'kontrahent'. Pominięty = wszystkie."),
                    ("zarchiwizowane", "boolean", "true = także zarchiwizowane definicje."),
                ]),
            McpToolKind.Read,
            ["GET /pola-wlasne/definicje", "GET /pola-wlasne/typy"]);

        public async ValueTask<McpToolResult> InvokeAsync(JsonObject arguments, McpToolContext context, CancellationToken cancellationToken)
        {
            var query = new Dictionary<string, string>(StringComparer.Ordinal);
            if ((string?)arguments["typEncji"] is { Length: > 0 } entity)
            {
                query["typEncji"] = entity;
            }

            if (arguments["zarchiwizowane"]?.GetValue<bool>() == true)
            {
                query["zarchiwizowane"] = "true";
            }

            var definitions = await context.Api.SendAsync(HttpMethod.Get, "/pola-wlasne/definicje", query, null, null, cancellationToken);
            if (!definitions.IsSuccess)
            {
                return ToolSupport.FromResponse(definitions);
            }

            var types = await context.Api.SendAsync(HttpMethod.Get, "/pola-wlasne/typy", null, null, null, cancellationToken);
            return McpToolResult.Ok(new JsonObject
            {
                ["definicje"] = JsonNode.Parse(definitions.Text),
                ["typy"] = types.IsSuccess ? JsonNode.Parse(types.Text) : null,
            }.ToJsonString());
        }
    }
}
