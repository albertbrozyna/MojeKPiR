
namespace MojeKpir.Mcp.Tests;

/// <summary>Warstwa MCP rozmawia z aplikacją wyłącznie przez REST: żadna referencja do rdzenia ani EF/bazy (ADR-052).</summary>
public sealed class IsolationTests
{
    private static readonly string[] Forbidden =
    [
        "MojeKpir.Domain", "MojeKpir.Application", "MojeKpir.Infrastructure", "MojeKpir.Api", "MojeKpir.Extensions.Abstractions",
        "Microsoft.EntityFrameworkCore", "Npgsql",
    ];

    [Fact]
    public void AssemblyMcp_NieReferencjujeRdzeniaAniBazy()
    {
        var references = typeof(MojeKpir.Mcp.Hosting.McpToolRegistry).Assembly.GetReferencedAssemblies().Select(name => name.Name!);

        references.Where(name => Forbidden.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal))).ShouldBeEmpty();
    }

    [Fact]
    public void KodMcp_NieUzywaBazyAniRefleksjiPoRdzeniu()
    {
        var root = Path.Combine(FindRepositoryRoot(), "src", "MojeKpir.Mcp");
        var sources = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

        foreach (var file in sources)
        {
            var text = File.ReadAllText(file);
            text.ShouldNotContain("using MojeKpir.Domain", Case.Sensitive, file);
            text.ShouldNotContain("using MojeKpir.Application", Case.Sensitive, file);
            text.ShouldNotContain("DbContext", Case.Sensitive, file);
        }
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MojeKpir.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Nie znaleziono MojeKpir.slnx.");
    }
}
