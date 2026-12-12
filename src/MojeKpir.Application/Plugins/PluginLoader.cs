using System.Reflection;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Extensions;
using MojeKpir.Extensions.Plugins;

namespace MojeKpir.Application.Plugins;

/// <summary>Wynik próby załadowania jednego pluginu.</summary>
public sealed record PluginLoadReport(string Directory, string? Id, Assembly? Assembly, string? Rejection)
{
    public bool Loaded => Assembly is not null;
}

/// <summary>
/// Ładuje pluginy (osobne DLL) z katalogu <c>Plugins:Directory</c> (domyślnie <c>plugins/</c> obok aplikacji).
/// Każdy podkatalog = jeden plugin z <c>plugin.json</c>. Ładowane są wyłącznie pluginy z listy <c>Plugins:Allowed</c>
/// (domyślnie żaden), zgodne z <see cref="ExtensionContract.Version"/>, z zgodnym (opcjonalnym) SHA-256.
/// Błąd jednego pluginu jest logowany i plugin pomijany; <c>Plugins:FailFast=true</c> zamienia to w wyjątek.
/// Załadowane assembly trafiają do <see cref="ModuleCatalog"/> — dalej obowiązują te same konwencje co dla rdzenia (ADR-045).
/// </summary>
public static partial class PluginLoader
{
    public static IReadOnlyList<PluginLoadReport> Load(IConfiguration configuration, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(logger);

        var directory = configuration["Plugins:Directory"];
        directory = string.IsNullOrWhiteSpace(directory) ? "plugins" : directory;
        if (!Path.IsPathRooted(directory))
        {
            directory = Path.Combine(AppContext.BaseDirectory, directory);
        }

        var failFast = configuration.GetValue("Plugins:FailFast", false);
        var allowed = configuration.GetSection("Plugins:Allowed").GetChildren().Select(c => c.Value).OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var reports = new List<PluginLoadReport>();
        if (!Directory.Exists(directory))
        {
            return reports;
        }

        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pluginDir in Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal))
        {
            var report = LoadOne(pluginDir, allowed, seenIds);
            reports.Add(report);
            if (report.Loaded)
            {
                LogLoaded(logger, report.Id, pluginDir);
            }
            else
            {
                LogRejected(logger, pluginDir, report.Id ?? "?", report.Rejection);
                if (failFast)
                {
                    throw new InvalidOperationException($"Plugin w {pluginDir} odrzucony (Plugins:FailFast=true): {report.Rejection}");
                }
            }
        }

        return reports;
    }

    private static PluginLoadReport LoadOne(string pluginDir, HashSet<string> allowed, HashSet<string> seenIds)
    {
        string? id = null;
        try
        {
            var manifestPath = Path.Combine(pluginDir, ExtensionContract.ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                return Reject(pluginDir, id, $"brak {ExtensionContract.ManifestFileName}");
            }

            var (manifest, error) = PluginManifest.TryParse(File.ReadAllText(manifestPath));
            if (manifest is null || error is not null)
            {
                return Reject(pluginDir, id, "manifest: " + error);
            }

            id = manifest.Id;
            if (!allowed.Contains(manifest.Id))
            {
                return Reject(pluginDir, id, "brak na liście Plugins:Allowed");
            }

            if (!seenIds.Add(manifest.Id))
            {
                return Reject(pluginDir, id, "duplikat identyfikatora pluginu");
            }

            if (!manifest.ContractVersion.IsSatisfiedBy(ExtensionContract.Version))
            {
                return Reject(pluginDir, id, $"niezgodna wersja kontraktu (plugin wymaga {manifest.ContractVersion.Min}..{manifest.ContractVersion.Max ?? "*"}, host {ExtensionContract.Version})");
            }

            var assemblyPath = Path.GetFullPath(Path.Combine(pluginDir, manifest.EntryAssembly));
            if (!assemblyPath.StartsWith(Path.GetFullPath(pluginDir) + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(assemblyPath))
            {
                return Reject(pluginDir, id, "entryAssembly poza katalogiem pluginu lub nie istnieje");
            }

            var bytes = File.ReadAllBytes(assemblyPath);
            if (manifest.Sha256 is not null
                && !Convert.ToHexString(SHA256.HashData(bytes)).Equals(manifest.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                return Reject(pluginDir, id, "suma SHA-256 pliku DLL nie zgadza się z manifestem");
            }

            // Ładowanie z już zweryfikowanych bajtów (nie ponownie ze ścieżki) zamyka okno TOCTOU między sprawdzeniem SHA-256 a załadowaniem.
            using var stream = new MemoryStream(bytes, writable: false);
            var assembly = new PluginLoadContext(manifest.Id, assemblyPath).LoadFromStream(stream);
            var types = assembly.GetTypes();
            if (!types.Any(t => t is { IsAbstract: false, IsInterface: false } && typeof(IModule).IsAssignableFrom(t)))
            {
                return Reject(pluginDir, id, "assembly nie zawiera implementacji IModule");
            }

            var declared = (manifest.Permissions ?? []).ToHashSet(StringComparer.Ordinal);
            var undeclared = types
                .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IPermissionProvider).IsAssignableFrom(t))
                .SelectMany(t => ((IPermissionProvider)Activator.CreateInstance(t)!).Permissions.Select(p => p.Kod))
                .Where(code => !declared.Contains(code))
                .ToList();
            return undeclared.Count > 0
                ? Reject(pluginDir, id, "uprawnienia niezadeklarowane w manifeście: " + string.Join(", ", undeclared))
                : new PluginLoadReport(pluginDir, id, assembly, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException
            or ReflectionTypeLoadException or TypeLoadException or InvalidOperationException or MissingMethodException or FileLoadException)
        {
            return Reject(pluginDir, id, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Plugin {PluginId} załadowany z {Directory}.")]
    private static partial void LogLoaded(ILogger logger, string? pluginId, string directory);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Plugin w {Directory} ({PluginId}) pominięty: {Reason}")]
    private static partial void LogRejected(ILogger logger, string directory, string pluginId, string? reason);

    private static PluginLoadReport Reject(string directory, string? id, string reason) => new(directory, id, null, reason);
}

/// <summary>Raport ładowania pluginów dostępny w DI (diagnostyka, testy).</summary>
public sealed record PluginRegistry(IReadOnlyList<PluginLoadReport> Reports);
