using MojeKpir.Mcp.Catalog;
using MojeKpir.Mcp.Tools;

namespace MojeKpir.Mcp.Tests;

/// <summary>Przewodnik agenta nie może się rozjechać z katalogiem narzędzi (dryf = agent szuka nieistniejących narzędzi).</summary>
public sealed class GuideTests
{
    private static readonly string Guide = GetAgentGuideToolProvider.LoadGuide();

    [Fact]
    public void KazdeNarzedzieJestOpisaneWPrzewodniku()
    {
        var missing = McpTestHost.Registry().Tools.Select(tool => tool.Descriptor.Name).Where(name => !Guide.Contains($"`{name}`", StringComparison.Ordinal));

        missing.ShouldBeEmpty("Odśwież tabelę narzędzi w docs/MCP-AGENT-GUIDE.md.");
    }

    [Fact]
    public void KazdeWykluczenieJestOpisaneWPrzewodniku()
    {
        var missing = McpExclusions.All.Where(exclusion => !Guide.Contains($"`{(exclusion.Method == "*" ? "*" : exclusion.Method)} {exclusion.PathPattern}`", StringComparison.Ordinal));

        missing.Select(exclusion => exclusion.PathPattern).ShouldBeEmpty();
    }

    [Fact]
    public void PrzewodnikMaWymaganeSekcjeIOdnosnikiDoSekcjiSaPoprawne()
    {
        foreach (var section in new[] { "Szybki start", "Konfiguracja serwera", "Model dostępu", "Katalog narzędzi", "Przepływy", "Błędy i jak je naprawić", "Rób / nie rób" })
        {
            GetAgentGuideToolProvider.Section(Guide, section).ShouldNotBeNull(section);
        }

        Guide.ShouldContain("nie jest porada podatkowa", Case.Insensitive);
    }
}
