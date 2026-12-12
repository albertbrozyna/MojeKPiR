using System.Text;
using System.Text.Json.Nodes;
using MojeKpir.Mcp.Abstractions;

namespace MojeKpir.Mcp.Tools;

/// <summary>get_agent_guide: osadzony przewodnik (docs/MCP-AGENT-GUIDE.md), całość lub wybrana sekcja — bez wywołań rozpoznawczych do API.</summary>
public sealed class GetAgentGuideToolProvider : IMcpToolProvider
{
    public IEnumerable<IMcpTool> GetTools(McpToolBuildContext context) => [new GetAgentGuideTool()];

    /// <summary>Treść przewodnika osadzona w assembly.</summary>
    public static string LoadGuide()
    {
        using var stream = typeof(GetAgentGuideToolProvider).Assembly.GetManifestResourceStream("MCP-AGENT-GUIDE.md")
            ?? throw new InvalidOperationException("Brak osadzonego przewodnika.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>Wyodrębnia sekcję nagłówka poziomu 2 (<c>## ...</c>) po fragmencie tytułu; <c>null</c> gdy brak.</summary>
    public static string? Section(string guide, string title)
    {
        var lines = guide.Split('\n');
        var start = Array.FindIndex(lines, line => line.StartsWith("## ", StringComparison.Ordinal) && line.Contains(title, StringComparison.OrdinalIgnoreCase));
        if (start < 0)
        {
            return null;
        }

        var end = Array.FindIndex(lines, start + 1, line => line.StartsWith("## ", StringComparison.Ordinal));
        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    private sealed class GetAgentGuideTool : IMcpTool
    {
        public McpToolDescriptor Descriptor { get; } = new(
            "get_agent_guide",
            "Przewodnik agenta",
            "Przewodnik po aplikacji i serwerze MCP: pojęcia, model tenantów, narzędzia z parametrami, typowe przepływy, kody błędów i naprawy, zasady bezpieczeństwa. Bez parametru zwraca spis sekcji; z 'section' (fragment tytułu) — treść sekcji; section='all' — całość.",
            ToolSupport.Schema([("section", "string", "Fragment tytułu sekcji ('##'), np. 'Przepływy'; 'all' = cały dokument.")]),
            McpToolKind.Read,
            [])
        {
            TrustedOutput = true,
        };

        public ValueTask<McpToolResult> InvokeAsync(JsonObject arguments, McpToolContext context, CancellationToken cancellationToken)
        {
            var guide = LoadGuide();
            var section = (string?)arguments["section"];
            if (string.IsNullOrWhiteSpace(section))
            {
                var toc = guide.Split('\n').Where(line => line.StartsWith("## ", StringComparison.Ordinal)).Select(line => "- " + line[3..].Trim());
                return ValueTask.FromResult(McpToolResult.Ok("Sekcje przewodnika (użyj get_agent_guide z section):\n" + string.Join('\n', toc)));
            }

            if (section.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                return ValueTask.FromResult(McpToolResult.Ok(guide));
            }

            return ValueTask.FromResult(Section(guide, section) is { } text
                ? McpToolResult.Ok(text)
                : McpToolResult.Error($"Nie ma sekcji zawierającej '{section}'. Wywołaj get_agent_guide bez parametru po spis."));
        }
    }
}
