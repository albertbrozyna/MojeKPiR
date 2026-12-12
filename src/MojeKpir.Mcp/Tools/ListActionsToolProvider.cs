using System.Text.Json.Nodes;
using MojeKpir.Mcp.Abstractions;

namespace MojeKpir.Mcp.Tools;

/// <summary>list_actions: katalog akcji (przycisków) zasobu oraz, gdy podano identyfikator, akcje dostępne teraz (<c>_actions</c> z powodem blokady).</summary>
public sealed class ListActionsToolProvider : IMcpToolProvider
{
    /// <summary>Znane typy zasobów → trasa odczytu pojedynczego zasobu. Nowy zasób = nowy wpis (lub własny dostawca).</summary>
    private static readonly IReadOnlyDictionary<string, string> ResourceRoutes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["kontrahent"] = "/kontrahenci/{id}",
    };

    public IEnumerable<IMcpTool> GetTools(McpToolBuildContext context) => [new ListActionsTool()];

    private sealed class ListActionsTool : IMcpTool
    {
        public McpToolDescriptor Descriptor { get; } = new(
            "list_actions",
            "Akcje zasobu",
            "Katalog akcji zasobu (kod, etykieta, wymagane uprawnienie). Z resourceId dodatkowo _actions konkretnego rekordu: które akcje są teraz dostępne i dlaczego zablokowane. Znane zasoby: kontrahent.",
            ToolSupport.Schema(
                [
                    ("resource", "string", "Typ zasobu, np. 'kontrahent'. Pominięty = wszystkie znane."),
                    ("resourceId", "string", "Identyfikator rekordu (UUID), aby odczytać jego bieżące _actions."),
                ]),
            McpToolKind.Read,
            ["GET /akcje/katalog"]);

        public async ValueTask<McpToolResult> InvokeAsync(JsonObject arguments, McpToolContext context, CancellationToken cancellationToken)
        {
            var resource = (string?)arguments["resource"];
            var resourceId = (string?)arguments["resourceId"];
            var query = resource is null ? null : new Dictionary<string, string> { ["typZasobu"] = resource };
            var catalog = await context.Api.SendAsync(HttpMethod.Get, "/akcje/katalog", query, null, null, cancellationToken);
            if (!catalog.IsSuccess)
            {
                return ToolSupport.FromResponse(catalog);
            }

            var result = new JsonObject { ["katalog"] = JsonNode.Parse(catalog.Text) };
            if (resourceId is not null)
            {
                if (resource is null || !ResourceRoutes.TryGetValue(resource, out var route))
                {
                    return McpToolResult.Error($"Dla resourceId podaj znany 'resource': {string.Join(", ", ResourceRoutes.Keys)}.");
                }

                if (!Guid.TryParse(resourceId, out var id))
                {
                    return McpToolResult.Error("resourceId musi być UUID.");
                }

                var record = await context.Api.SendAsync(HttpMethod.Get, route.Replace("{id}", id.ToString("D"), StringComparison.Ordinal), null, null, null, cancellationToken);
                if (!record.IsSuccess)
                {
                    return ToolSupport.FromResponse(record);
                }

                result["akcjeRekordu"] = JsonNode.Parse(record.Text)?["_actions"]?.DeepClone();
            }

            return McpToolResult.Ok(result.ToJsonString());
        }
    }
}
