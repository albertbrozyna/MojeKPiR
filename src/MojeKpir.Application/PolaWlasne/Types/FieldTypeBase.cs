using System.Globalization;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne.Types;

/// <summary>Wspólna baza typów pól: pomocniki JSON, błędy i domyślne zachowania (brak filtrów/sortowania, brak opcji).</summary>
public abstract class FieldTypeBase : IFieldType
{
    public abstract string Key { get; }

    public abstract string DisplayName { get; }

    public virtual IReadOnlyList<string> FilterOperators => [];

    public virtual FieldSortKind SortKind => FieldSortKind.None;

    public virtual string OptionsSchemaJson => """{"type":"object","additionalProperties":false,"properties":{}}""";

    public abstract string ValueSchemaJson(FieldNode? options);

    public virtual Result ValidateOptions(FieldNode? options, IReferenceResolver references) => CheckKnownOptions(options);

    public abstract ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken);

    public virtual Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context) => UnsupportedFilter(op);

    public abstract FieldUiHints UiHints(FieldNode? options);

    protected static Error Invalid(string message) => Error.Validation("pole_wlasne.wartosc", message);

    protected static Error InvalidOptions(string message) => Error.Validation("pole_wlasne.opcje", message);

    protected static Result<FieldFilterPlan> UnsupportedFilter(string op) => Error.Validation("pole_wlasne.filtr", $"Operator '{op}' nie jest dostępny dla tego typu pola.");

    protected static Result<FieldNode> Ok<T>(T value) => FieldNode.Of(value);

    /// <summary>Opcje muszą być obiektem (lub brakiem) i zawierać wyłącznie wskazane nazwy.</summary>
    protected static Result CheckKnownOptions(FieldNode? options, params string[] allowed)
    {
        if (options is null or { Kind: FieldKind.Null })
        {
            return Result.Success();
        }

        if (options.Kind != FieldKind.Map)
        {
            return InvalidOptions("Opcje muszą być obiektem JSON.");
        }

        foreach (var property in options.EnumerateObject())
        {
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                return InvalidOptions($"Nieznana opcja '{property.Name}'.");
            }
        }

        return Result.Success();
    }

    protected static FieldNode? Option(FieldNode? options, string name) =>
        options is { Kind: FieldKind.Map } o && o.TryGetProperty(name, out var v) && v.Kind != FieldKind.Null ? v : null;

    protected static Result<int?> IntOption(FieldNode? options, string name, int min, int max)
    {
        if (Option(options, name) is not { } v)
        {
            return Result<int?>.Success(null);
        }

        return v.Kind == FieldKind.Number && v.TryGetInt32(out var i) && i >= min && i <= max
            ? Result<int?>.Success(i)
            : InvalidOptions($"Opcja '{name}' musi być liczbą całkowitą {min}–{max}.");
    }

    protected static Result<decimal?> DecimalOption(FieldNode? options, string name)
    {
        if (Option(options, name) is not { } v)
        {
            return Result<decimal?>.Success(null);
        }

        return TryDecimal(v, out var d) ? Result<decimal?>.Success(d) : InvalidOptions($"Opcja '{name}' musi być liczbą.");
    }

    protected static bool TryDecimal(FieldNode value, out decimal result)
    {
        result = 0;
        return value.Kind switch
        {
            FieldKind.Number => value.TryGetDecimal(out result),
            FieldKind.Text => decimal.TryParse(value.GetString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result),
            _ => false,
        };
    }

    protected static bool TryDecimal(string raw, out decimal result) =>
        decimal.TryParse(raw, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result);

    /// <summary>Usuwa nieznaczące zera końcowe (kanoniczna postać liczby).</summary>
    protected static decimal Canonical(decimal value) => value / 1.0000000000000000000000000000m;
}
