using MojeKpir.Domain.PolaWlasne;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.PolaWlasne;

public interface IDefinicjaPolaRepository
{
    void Add(DefinicjaPola definicja);

    Task<DefinicjaPola?> GetAsync(DefinicjaPolaId id, CancellationToken cancellationToken);

    /// <summary>Definicje bieżącego tenanta posortowane (kolejność, klucz); <paramref name="zarchiwizowane"/> = <c>null</c> → wszystkie.</summary>
    Task<IReadOnlyList<DefinicjaPola>> ListAsync(string? typEncji, bool? zarchiwizowane, CancellationToken cancellationToken);
}

/// <summary>Rejestr typów pól, rozszerzalnych encji i celów referencji, zbudowany ze skanu assembly (rdzeń + pluginy).</summary>
public sealed class CustomFieldRegistry : IReferenceResolver
{
    private readonly Dictionary<string, IFieldType> _types;
    private readonly Dictionary<string, ICustomFieldsHost> _hosts;
    private readonly Dictionary<string, ICustomFieldReferenceTarget> _targets;

    public CustomFieldRegistry(IEnumerable<IFieldType> types, IEnumerable<ICustomFieldsHost> hosts, IEnumerable<ICustomFieldReferenceTarget> targets)
    {
        ArgumentNullException.ThrowIfNull(types);
        ArgumentNullException.ThrowIfNull(hosts);
        ArgumentNullException.ThrowIfNull(targets);
        _types = Unique(types, t => t.Key, "typ pola");
        _hosts = Unique(hosts, h => h.EntityType, "rozszerzalna encja");
        _targets = Unique(targets, t => t.EntityType, "cel referencji");
    }

    public IReadOnlyCollection<IFieldType> Types => _types.Values;

    public IReadOnlyCollection<ICustomFieldsHost> Hosts => _hosts.Values;

    public IFieldType? Type(string? key) => key is not null && _types.TryGetValue(key, out var t) ? t : null;

    public ICustomFieldsHost? Host(string? entityType) => entityType is not null && _hosts.TryGetValue(entityType, out var h) ? h : null;

    public bool IsKnownEntity(string entityType) => _targets.ContainsKey(entityType);

    public async Task<bool> ExistsAsync(string entityType, Guid id, CancellationToken cancellationToken) =>
        _targets.TryGetValue(entityType, out var target) && await target.ExistsAsync(id, cancellationToken).ConfigureAwait(false);

    private static Dictionary<string, T> Unique<T>(IEnumerable<T> items, Func<T, string> key, string what)
    {
        var result = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (!result.TryAdd(key(item), item))
            {
                throw new InvalidOperationException($"Zduplikowany {what} '{key(item)}' w rejestrze pól własnych.");
            }
        }

        return result;
    }
}

internal static class PolaWlasneSupport
{
    public const string Purpose = "pole-wlasne";
    public const string FieldPrefix = "polaWlasne.";

    /// <summary>Tekst możliwy do zapisu w PostgreSQL (text/jsonb): bez NUL i bez samotnych surogatów — inaczej baza odrzuca zapis/zapytanie (błąd 500).</summary>
    public static bool IsStorableText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        return !HasLoneSurrogate(text);
    }

    private static bool HasLoneSurrogate(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    public static Security.EncryptionContext Context(TenantId tenant, string entityType, Guid entityId, string key) =>
        new(tenant, Purpose, $"{entityType}:{entityId}:{key}");
}
