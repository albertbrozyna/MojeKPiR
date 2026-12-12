using System.Text.Json;
using System.Text.Json.Serialization;

namespace MojeKpir.Extensions.Plugins;

/// <summary>Zakres wersji kontraktu obsługiwany przez plugin (<see cref="Max"/> pusty = dowolna późniejsza w tej samej wersji głównej).</summary>
public sealed record ContractVersionRange(string Min, string? Max = null)
{
    public bool IsSatisfiedBy(Version host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!Version.TryParse(Min, out var min) || (Max is not null && !Version.TryParse(Max, out _)))
        {
            return false;
        }

        var max = Max is null ? null : Version.Parse(Max);
        return host.Major == min.Major && host >= min && (max is null || host <= max);
    }
}

/// <summary>Manifest <c>plugin.json</c> pluginu (ADR-045).</summary>
public sealed record PluginManifest(
    string Id,
    string Name,
    string Version,
    ContractVersionRange ContractVersion,
    string EntryAssembly,
    IReadOnlyList<string>? Permissions = null,
    string? Sha256 = null)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Wczytuje manifest; zwraca błędy walidacji zamiast rzucać wyjątek przy nieprawidłowej treści.</summary>
    public static (PluginManifest? Manifest, string? Error) TryParse(string json)
    {
        try
        {
            var manifest = JsonSerializer.Deserialize<PluginManifest>(json, Options);
            return manifest is null ? (null, "pusty manifest") : (manifest, manifest.Validate());
        }
        catch (JsonException ex)
        {
            return (null, "niepoprawny JSON: " + ex.Message);
        }
    }

    /// <summary>Zwraca opis pierwszego błędu albo <c>null</c>, gdy manifest jest poprawny strukturalnie.</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Id) || !System.Text.RegularExpressions.Regex.IsMatch(Id, "^[a-z0-9][a-z0-9._-]{0,63}$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)))
        {
            return "id musi pasować do ^[a-z0-9][a-z0-9._-]{0,63}$";
        }

        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Version) || !System.Version.TryParse(Version, out _))
        {
            return "name i version (np. 1.2.0) są wymagane";
        }

        if (ContractVersion is null || !System.Version.TryParse(ContractVersion.Min, out _))
        {
            return "contractVersion.min jest wymagane";
        }

        if (string.IsNullOrWhiteSpace(EntryAssembly)
            || EntryAssembly.Contains('/', StringComparison.Ordinal) || EntryAssembly.Contains('\\', StringComparison.Ordinal)
            || !EntryAssembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            return "entryAssembly musi być nazwą pliku .dll w katalogu pluginu";
        }

        if (Sha256 is not null && !System.Text.RegularExpressions.Regex.IsMatch(Sha256, "^[0-9a-fA-F]{64}$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)))
        {
            return "sha256 musi mieć 64 znaki szesnastkowe";
        }

        return null;
    }
}
