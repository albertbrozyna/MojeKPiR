using System.Reflection;
using MojeKpir.Mcp.Abstractions;
using MojeKpir.Mcp.Catalog;
using MojeKpir.Mcp.Configuration;

namespace MojeKpir.Mcp.Hosting;

/// <summary>Katalog narzędzi zbudowany ze wszystkich <see cref="IMcpToolProvider"/> (skanowanie assembly). Gwarantuje unikalne, poprawne nazwy.</summary>
public sealed class McpToolRegistry
{
    private readonly Dictionary<string, IMcpTool> _tools;

    public McpToolRegistry(IEnumerable<IMcpToolProvider> providers, OpenApiSnapshot snapshot, McpOptions options)
    {
        var context = new McpToolBuildContext(snapshot, options);
        _tools = new Dictionary<string, IMcpTool>(StringComparer.Ordinal);
        foreach (var tool in providers.SelectMany(provider => provider.GetTools(context)))
        {
            var name = tool.Descriptor.Name;
            if (!ToolNaming.IsValid(name))
            {
                throw new InvalidOperationException($"Niepoprawna nazwa narzędzia MCP '{name}'.");
            }

            if (options.DisabledTools.Contains(name, StringComparer.Ordinal))
            {
                continue;
            }

            if (!_tools.TryAdd(name, tool))
            {
                throw new InvalidOperationException($"Zduplikowana nazwa narzędzia MCP '{name}'.");
            }
        }
    }

    public IReadOnlyCollection<IMcpTool> Tools => _tools.Values;

    public IMcpTool? Find(string name) => _tools.GetValueOrDefault(name);

    /// <summary>Znajduje i tworzy dostawców narzędzi (bezparametrowy konstruktor) w podanych assembly.</summary>
    public static IReadOnlyList<IMcpToolProvider> DiscoverProviders(IEnumerable<Assembly> assemblies) =>
    [
        .. assemblies
            .Distinct()
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsAbstract: false, IsInterface: false } && typeof(IMcpToolProvider).IsAssignableFrom(type) && type.GetConstructor(Type.EmptyTypes) is not null)
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .Select(type => (IMcpToolProvider)Activator.CreateInstance(type)!),
    ];
}
