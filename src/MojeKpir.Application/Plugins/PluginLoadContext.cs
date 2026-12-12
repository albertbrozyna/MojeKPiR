using System.Reflection;
using System.Runtime.Loader;

namespace MojeKpir.Application.Plugins;

/// <summary>
/// Izolowany kontekst ładowania jednego pluginu: zależności własne pluginu rozwiązywane z jego katalogu
/// (<c>.deps.json</c>), a Abstractions, rdzeń MojeKpir.*, Microsoft.*, System.* i biblioteki już załadowane
/// przez hosta są współdzielone (jedna tożsamość typów — inaczej <c>IModule</c>/<c>IEndpoint</c> byłyby niezgodne).
/// Nie jest kolekcjonowalny: ASP.NET Core nie wspiera wyładowania endpointów/DI w trakcie działania (ADR-045).
/// </summary>
internal sealed class PluginLoadContext(string pluginId, string entryAssemblyPath) : AssemblyLoadContext("plugin:" + pluginId)
{
    private static readonly string[] SharedPrefixes = ["MojeKpir.", "Microsoft.", "System.", "FluentValidation", "Scrutor", "netstandard", "mscorlib"];

    private readonly AssemblyDependencyResolver _resolver = new(entryAssemblyPath);

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name ?? string.Empty;
        if (SharedPrefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal))
            || Default.Assemblies.Any(a => string.Equals(a.GetName().Name, name, StringComparison.Ordinal)))
        {
            return null; // host (domyślny kontekst)
        }

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is null ? null : LoadFromAssemblyPath(path);
    }

    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path is null ? nint.Zero : LoadUnmanagedDllFromPath(path);
    }
}
