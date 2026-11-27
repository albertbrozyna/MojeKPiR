using System.Reflection;
using Microsoft.Extensions.Configuration;

namespace MojeKpir.Application.Abstractions.Modules;

/// <summary>Lista włączonych modułów (konfiguracja <c>Modules:Enabled</c>; brak wpisu = wszystkie) i assembly do skanowania.</summary>
public sealed class ModuleCatalog
{
    private ModuleCatalog(IReadOnlyList<IModule> modules, IReadOnlyList<Assembly> assemblies)
    {
        Modules = modules;
        Assemblies = assemblies;
    }

    public IReadOnlyList<IModule> Modules { get; }

    /// <summary>Assembly rdzenia i włączonych modułów (skanowane przez Scrutor i rejestrację endpointów).</summary>
    public IReadOnlyList<Assembly> Assemblies { get; }

    public static ModuleCatalog Create(IConfiguration configuration, params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);

        // Pluginy: moduł jako osobne DLL + wpis nazwy assembly w konfiguracji — bez edycji Program.cs (OCP, SPEC §9.9).
        var extraSection = configuration.GetSection("Modules:ExtraAssemblies");
        var extraAssemblies = extraSection.Exists()
            ? extraSection.GetChildren().Select(c => Assembly.Load(c.Value!))
            : [];
        var allAssemblies = assemblies.Concat(extraAssemblies).Distinct().ToArray();

        var section = configuration.GetSection("Modules:Enabled");
        var enabled = section.Exists() ? section.GetChildren().Select(c => c.Value!).ToArray() : null;
        var all = allAssemblies
            .Distinct()
            .SelectMany(a => a.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IModule).IsAssignableFrom(t)))
            .Select(t => (IModule)Activator.CreateInstance(t)!)
            .ToList();

        var modules = enabled is null
            ? all
            : all.Where(m => enabled.Contains(m.Name, StringComparer.OrdinalIgnoreCase)).ToList();

        var unknown = enabled?.Except(all.Select(m => m.Name), StringComparer.OrdinalIgnoreCase).ToArray() ?? [];
        if (unknown.Length > 0)
        {
            throw new InvalidOperationException($"Nieznane moduły w Modules:Enabled: {string.Join(", ", unknown)}.");
        }

        var moduleAssemblies = modules.Select(m => m.GetType().Assembly);
        return new ModuleCatalog(modules, allAssemblies.Concat(moduleAssemblies).Distinct().ToList());
    }
}
