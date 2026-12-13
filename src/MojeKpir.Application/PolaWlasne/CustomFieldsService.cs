using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.PolaWlasne;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne;

public sealed record CustomFieldFilter(string Key, FieldFilterPlan Plan);

public sealed record CustomFieldSort(string Key, FieldSortKind Kind);

/// <summary>Filtry po polach własnych zwalidowane względem aktywnych, przeszukiwalnych definicji (gotowe do przekazania do repozytorium).</summary>
public sealed record CustomFieldQuery(IReadOnlyList<CustomFieldFilter> Filters);

/// <summary>
/// Kontrakt dla encji rozszerzalnych: zapis wartości (walidacja względem aktywnych definicji, wymagalność, domyślne, szyfrowanie pól
/// wrażliwych), odczyt i budowa zapytań. Encja opt-in wywołuje te metody ze swoich handlerów — bez wiedzy o typach pól.
/// </summary>
public interface ICustomFieldsService
{
    /// <summary>Ładuje aktywne definicje do pamięci zakresu żądania (wymagane przed synchronicznymi dostawcami metadanych).</summary>
    Task PreloadAsync(string entityType, CancellationToken cancellationToken);

    /// <summary>Aktywne definicje załadowane przez <see cref="PreloadAsync"/> lub inne wywołania w tym żądaniu.</summary>
    IReadOnlyList<DefinicjaPola> Loaded(string entityType);

    /// <summary>
    /// Scala <paramref name="input"/> z zapisanymi wartościami encji: <c>null</c> w słowniku usuwa wartość, brak klucza zostawia ją bez zmian;
    /// <c>input == null</c> przy edycji nic nie zmienia. Dla nowej encji dopisuje wartości domyślne. Waliduje wymagalność i nieznane klucze.
    /// </summary>
    Task<Result> ApplyAsync(string entityType, object entity, Guid entityId, IReadOnlyDictionary<string, FieldNode>? input, bool isNew, CancellationToken cancellationToken);

    /// <summary>Wartości aktywnych pól do odpowiedzi API; pola wrażliwe tylko gdy <paramref name="includeSensitive"/> (szczegóły), nigdy na listach.</summary>
    Task<IReadOnlyDictionary<string, FieldNode>?> ReadAsync(string entityType, object entity, Guid entityId, bool includeSensitive, CancellationToken cancellationToken);

    /// <summary>Waliduje surowe filtry <c>klucz</c> / <c>klucz.operator</c> → wartość względem aktywnych, przeszukiwalnych definicji.</summary>
    Task<Result<CustomFieldQuery>> ParseFiltersAsync(string entityType, IReadOnlyDictionary<string, string>? raw, CancellationToken cancellationToken);

    /// <summary>Opcje definicji jako drzewo wartości (<c>null</c>, gdy brak).</summary>
    FieldNode? OptionsOf(DefinicjaPola definition);

    /// <summary>Nazwy sortowania (<c>polaWlasne.klucz</c>) dostępne dla aktywnych, przeszukiwalnych i sortowalnych pól.</summary>
    Task<IReadOnlyList<string>> SortNamesAsync(string entityType, CancellationToken cancellationToken);

    /// <summary>Rozwiązuje nazwę sortowania <c>polaWlasne.klucz</c> (lub <c>null</c>, gdy to nie pole własne).</summary>
    Task<CustomFieldSort?> ResolveSortAsync(string entityType, string sortName, CancellationToken cancellationToken);
}

internal sealed class CustomFieldsService(
    IDefinicjaPolaRepository definitions, CustomFieldRegistry registry, ICustomFieldsAccessor accessor, IFieldEncryptor encryptor, ITenantContext tenant, IFieldNodeParser parser)
    : ICustomFieldsService
{
    private static readonly string[] OperatorSuffixes = ["eq", "contains", "gt", "lt"];
    private readonly Dictionary<string, IReadOnlyList<DefinicjaPola>> _cache = new(StringComparer.Ordinal);

    public async Task PreloadAsync(string entityType, CancellationToken cancellationToken) =>
        _ = await ActiveAsync(entityType, cancellationToken).ConfigureAwait(false);

    public IReadOnlyList<DefinicjaPola> Loaded(string entityType) =>
        _cache.TryGetValue(entityType, out var list)
            ? list
            : throw new InvalidOperationException($"Definicje pól własnych '{entityType}' nie zostały załadowane — wywołaj PreloadAsync w handlerze.");

    public async Task<Result> ApplyAsync(
        string entityType, object entity, Guid entityId, IReadOnlyDictionary<string, FieldNode>? input, bool isNew, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (input is null && !isNew)
        {
            return Result.Success();
        }

        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var active = (await ActiveAsync(entityType, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Klucz, StringComparer.Ordinal);
        var original = accessor.Get(entity);
        var merged = original;
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        foreach (var (key, value) in input ?? new Dictionary<string, FieldNode>())
        {
            var name = PolaWlasneSupport.FieldPrefix + key;
            if (!active.TryGetValue(key, out var definition))
            {
                errors[name] = ["Nieznane pole własne."];
                continue;
            }

            if (value.Kind is FieldKind.Null)
            {
                merged = merged.Without(key);
                continue;
            }

            var stored = await StoreAsync(entityType, entityId, tenantId, definition, value, cancellationToken).ConfigureAwait(false);
            if (stored.IsFailure)
            {
                errors[name] = [stored.Error.Message];
            }
            else
            {
                merged = merged.With(key, stored.Value);
            }
        }

        foreach (var definition in active.Values)
        {
            var name = PolaWlasneSupport.FieldPrefix + definition.Klucz;
            if (errors.ContainsKey(name))
            {
                continue;
            }

            if (isNew && definition.DomyslnaJson is { } defaultJson && !merged.Stored.ContainsKey(definition.Klucz) && !(input?.ContainsKey(definition.Klucz) ?? false))
            {
                var stored = await StoreAsync(entityType, entityId, tenantId, definition, parser.Parse(defaultJson), cancellationToken).ConfigureAwait(false);
                if (stored.IsSuccess)
                {
                    merged = merged.With(definition.Klucz, stored.Value);
                }
            }

            if (definition.Wymagane && !merged.Stored.ContainsKey(definition.Klucz))
            {
                errors[name] = ["Pole jest wymagane."];
            }
        }

        if (errors.Count > 0)
        {
            return Error.Validation("pole_wlasne.niepoprawne", "Wartości pól własnych są niepoprawne.", errors).WithKey("pole_wlasne.niepoprawne.wartosci");
        }

        if (!merged.Equals(original))
        {
            accessor.Set(entity, merged);
        }

        return Result.Success();
    }

    public async Task<IReadOnlyDictionary<string, FieldNode>?> ReadAsync(
        string entityType, object entity, Guid entityId, bool includeSensitive, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var active = await ActiveAsync(entityType, cancellationToken).ConfigureAwait(false);
        if (active.Count == 0)
        {
            return null;
        }

        var stored = accessor.Get(entity).Stored;
        var result = new Dictionary<string, FieldNode>(StringComparer.Ordinal);
        foreach (var definition in active)
        {
            if (!stored.TryGetValue(definition.Klucz, out var value))
            {
                continue;
            }

            if (CustomFieldValues.IsEncrypted(value, out var ciphertext))
            {
                if (!includeSensitive || tenant.Current is not { } tenantId)
                {
                    continue;
                }

                var plain = await encryptor.DecryptAsync(ciphertext!, PolaWlasneSupport.Context(tenantId, entityType, entityId, definition.Klucz), cancellationToken).ConfigureAwait(false);
                result[definition.Klucz] = parser.Parse(plain);
            }
            else
            {
                result[definition.Klucz] = value;
            }
        }

        return result;
    }

    public async Task<Result<CustomFieldQuery>> ParseFiltersAsync(string entityType, IReadOnlyDictionary<string, string>? raw, CancellationToken cancellationToken)
    {
        if (raw is not { Count: > 0 })
        {
            return new CustomFieldQuery([]);
        }

        if (raw.Count > 5)
        {
            return Error.Validation("pole_wlasne.filtr", "Najwyżej 5 filtrów po polach własnych.");
        }

        var active = (await ActiveAsync(entityType, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Klucz, StringComparer.Ordinal);
        var filters = new List<CustomFieldFilter>();
        foreach (var (name, value) in raw)
        {
            var (key, op) = SplitFilterName(name);
            if (!active.TryGetValue(key, out var definition) || !definition.Przeszukiwalne || registry.Type(definition.Typ) is not { } type)
            {
                return Error.Validation("pole_wlasne.filtr", $"Pole własne '{key}' nie istnieje lub nie jest przeszukiwalne.");
            }

            var effective = op ?? (type.FilterOperators.Count > 0 ? type.FilterOperators[0] : null);
            if (effective is null || !type.FilterOperators.Contains(effective, StringComparer.Ordinal))
            {
                return Error.Validation("pole_wlasne.filtr", $"Operator '{op}' nie jest dostępny dla pola '{key}'.");
            }

            if (string.IsNullOrWhiteSpace(value) || value.Length > 200 || !PolaWlasneSupport.IsStorableText(value))
            {
                return Error.Validation("pole_wlasne.filtr", $"Wartość filtra '{key}' jest wymagana (do 200 znaków).");
            }

            var plan = type.PlanFilter(effective, value, Context(definition));
            if (plan.IsFailure)
            {
                return plan.Error;
            }

            filters.Add(new CustomFieldFilter(key, plan.Value));
        }

        return new CustomFieldQuery(filters);
    }

    public async Task<IReadOnlyList<string>> SortNamesAsync(string entityType, CancellationToken cancellationToken) =>
        [.. (await ActiveAsync(entityType, cancellationToken).ConfigureAwait(false))
            .Where(d => d.Przeszukiwalne && registry.Type(d.Typ)?.SortKind is { } kind and not FieldSortKind.None)
            .Select(d => PolaWlasneSupport.FieldPrefix + d.Klucz)];

    public async Task<CustomFieldSort?> ResolveSortAsync(string entityType, string sortName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sortName);
        if (!sortName.StartsWith(PolaWlasneSupport.FieldPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var key = sortName[PolaWlasneSupport.FieldPrefix.Length..];
        var definition = (await ActiveAsync(entityType, cancellationToken).ConfigureAwait(false)).FirstOrDefault(d => d.Klucz == key && d.Przeszukiwalne);
        return definition is not null && registry.Type(definition.Typ) is { SortKind: not FieldSortKind.None } type ? new CustomFieldSort(key, type.SortKind) : null;
    }

    private static (string Key, string? Op) SplitFilterName(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot > 0 && OperatorSuffixes.Contains(name[(dot + 1)..], StringComparer.Ordinal) ? (name[..dot], name[(dot + 1)..]) : (name, null);
    }

    private FieldContext Context(DefinicjaPola definition) =>
        new(definition.Klucz, OptionsOf(definition), registry);

    public FieldNode? OptionsOf(DefinicjaPola definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.OpcjeJson is null ? null : parser.Parse(definition.OpcjeJson);
    }

    private async Task<Result<FieldNode>> StoreAsync(
        string entityType, Guid entityId, Domain.SharedKernel.Primitives.TenantId tenantId, DefinicjaPola definition, FieldNode value, CancellationToken cancellationToken)
    {
        if (registry.Type(definition.Typ) is not { } type)
        {
            return Error.Failure("pole_wlasne.typ_nieznany", $"Typ pola '{definition.Typ}' nie jest zarejestrowany (brak pluginu?).");
        }

        var normalized = await type.NormalizeAsync(value, Context(definition), cancellationToken).ConfigureAwait(false);
        if (normalized.IsFailure || !definition.Wrazliwe)
        {
            return normalized;
        }

        var cipher = await encryptor.EncryptAsync(
            normalized.Value.ToJson(), PolaWlasneSupport.Context(tenantId, entityType, entityId, definition.Klucz), cancellationToken).ConfigureAwait(false);
        return CustomFieldValues.WrapEncrypted(cipher);
    }

    private async Task<IReadOnlyList<DefinicjaPola>> ActiveAsync(string entityType, CancellationToken cancellationToken)
    {
        if (!_cache.TryGetValue(entityType, out var list))
        {
            list = await definitions.ListAsync(entityType, zarchiwizowane: false, cancellationToken).ConfigureAwait(false);
            _cache[entityType] = list;
        }

        return list;
    }
}
