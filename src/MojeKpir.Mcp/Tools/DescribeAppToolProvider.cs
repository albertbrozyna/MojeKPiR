using System.Text.Json.Nodes;
using MojeKpir.Mcp.Abstractions;

namespace MojeKpir.Mcp.Tools;

/// <summary>describe_app: jedno wywołanie zamiast serii zapytań rozpoznawczych — tożsamość, firma, uprawnienia, menu oraz tryb serwera MCP.</summary>
public sealed class DescribeAppToolProvider : IMcpToolProvider
{
    public IEnumerable<IMcpTool> GetTools(McpToolBuildContext context) => [new DescribeAppTool()];

    private sealed class DescribeAppTool : IMcpTool
    {
        public McpToolDescriptor Descriptor { get; } = new(
            "describe_app",
            "Przegląd aplikacji i bieżących uprawnień",
            "Zacznij tutaj. Zwraca: kontekst (użytkownik/klucz, aktywna firma), kody uprawnień poświadczenia, menu modułów oraz tryb serwera MCP (allowWrite). Pełny przewodnik: get_agent_guide.",
            ToolSupport.Schema([]),
            McpToolKind.Read,
            ["GET /me/kontekst", "GET /me/uprawnienia", "GET /me/nawigacja"]);

        public async ValueTask<McpToolResult> InvokeAsync(JsonObject arguments, McpToolContext context, CancellationToken cancellationToken)
        {
            var result = new JsonObject
            {
                ["mcp"] = new JsonObject
                {
                    ["allowWrite"] = context.Options.AllowWrite,
                    ["note"] = context.Options.AllowWrite
                        ? "Zapisy włączone; operacje trudne do cofnięcia wymagają confirm=true."
                        : "Tryb tylko do odczytu (Mcp:AllowWrite=false): narzędzia zapisu są niedostępne.",
                },
            };

            foreach (var (key, path) in new[] { ("kontekst", "/me/kontekst"), ("uprawnienia", "/me/uprawnienia"), ("nawigacja", "/me/nawigacja") })
            {
                var response = await context.Api.SendAsync(HttpMethod.Get, path, null, null, null, cancellationToken);
                result[key] = response.IsSuccess
                    ? ParseOrText(response.Text)
                    : new JsonObject { ["status"] = response.Status, ["error"] = response.Text.Length > 500 ? response.Text[..500] : response.Text };
            }

            return McpToolResult.Ok(result.ToJsonString());
        }

        private static JsonNode? ParseOrText(string text)
        {
            try
            {
                return JsonNode.Parse(text);
            }
            catch (System.Text.Json.JsonException)
            {
                return JsonValue.Create(text);
            }
        }
    }
}
