using System.Globalization;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne.Types;

/// <summary>Wspólna logika typów liczbowych: zakres <c>min</c>/<c>max</c>, filtry <c>eq</c>/<c>gt</c>/<c>lt</c>, sortowanie numeryczne.</summary>
public abstract class NumberLikeFieldType : FieldTypeBase
{
    protected abstract string UiType { get; }

    protected abstract string JsonSchemaType { get; }

    public override IReadOnlyList<string> FilterOperators => ["eq", "gt", "lt"];

    public override FieldSortKind SortKind => FieldSortKind.Number;

    public override string OptionsSchemaJson => OptionsSchemaText;

    protected abstract string OptionsSchemaText { get; }

    protected abstract string[] OptionNames { get; }

    public override string ValueSchemaJson(FieldNode? options)
    {
        var min = DecimalOption(options, "min");
        var max = DecimalOption(options, "max");
        var parts = new List<string> { $"\"type\":\"{JsonSchemaType}\"" };
        if (min is { IsSuccess: true, Value: { } lo })
        {
            parts.Add($"\"minimum\":{lo.ToString(CultureInfo.InvariantCulture)}");
        }

        if (max is { IsSuccess: true, Value: { } hi })
        {
            parts.Add($"\"maximum\":{hi.ToString(CultureInfo.InvariantCulture)}");
        }

        return "{" + string.Join(',', parts) + "}";
    }

    public override Result ValidateOptions(FieldNode? options, IReferenceResolver references)
    {
        var known = CheckKnownOptions(options, OptionNames);
        if (known.IsFailure)
        {
            return known;
        }

        var min = DecimalOption(options, "min");
        var max = DecimalOption(options, "max");
        if (min.IsFailure)
        {
            return min.Error;
        }

        if (max.IsFailure)
        {
            return max.Error;
        }

        return min.Value is { } lo && max.Value is { } hi && lo > hi ? InvalidOptions("Opcja 'min' nie może być większa niż 'max'.") : ValidateExtraOptions(options);
    }

    public override ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (input.Kind is not (FieldKind.Number or FieldKind.Text) || !TryDecimal(input, out var value))
        {
            return ValueTask.FromResult<Result<FieldNode>>(Invalid("Wartość musi być liczbą."));
        }

        var error = CheckValue(value, context.Options);
        if (error is null && DecimalOption(context.Options, "min").Value is { } lo && value < lo)
        {
            error = $"Wartość nie może być mniejsza niż {lo.ToString(CultureInfo.InvariantCulture)}.";
        }

        if (error is null && DecimalOption(context.Options, "max").Value is { } hi && value > hi)
        {
            error = $"Wartość nie może być większa niż {hi.ToString(CultureInfo.InvariantCulture)}.";
        }

        return ValueTask.FromResult(error is null ? Ok(Canonical(value)) : (Result<FieldNode>)Invalid(error));
    }

    public override Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryDecimal(raw.Trim(), out var value) || CheckValue(value, null) is not null)
        {
            return Error.Validation("pole_wlasne.filtr", "Wartość filtra musi być poprawną liczbą.");
        }

        return op switch
        {
            "eq" => new FieldFilterPlan(FieldFilterKind.JsonContains, ContainsValue: FieldNode.Of(Canonical(value))),
            "gt" => new FieldFilterPlan(FieldFilterKind.NumberGreater, Number: value),
            "lt" => new FieldFilterPlan(FieldFilterKind.NumberLess, Number: value),
            _ => UnsupportedFilter(op),
        };
    }

    public override FieldUiHints UiHints(FieldNode? options) => new(
        UiType, Min: DecimalOption(options, "min").Value, Max: DecimalOption(options, "max").Value);

    protected virtual Result ValidateExtraOptions(FieldNode? options) => Result.Success();

    /// <summary>Ograniczenia typu niezależne od <c>min</c>/<c>max</c> (całkowitość, liczba miejsc); komunikat błędu lub <c>null</c>.</summary>
    protected abstract string? CheckValue(decimal value, FieldNode? options);
}

public sealed class IntegerFieldType : NumberLikeFieldType
{
    public override string Key => "integer";

    public override string DisplayName => "Liczba całkowita";

    protected override string UiType => "integer";

    protected override string JsonSchemaType => "integer";

    protected override string OptionsSchemaText => """{"type":"object","additionalProperties":false,"properties":{"min":{"type":"number"},"max":{"type":"number"}}}""";

    protected override string[] OptionNames => ["min", "max"];

    protected override string? CheckValue(decimal value, FieldNode? options) =>
        value != decimal.Truncate(value) || Math.Abs(value) > 9_007_199_254_740_991m ? "Wartość musi być liczbą całkowitą." : null;
}

public sealed class DecimalFieldType : NumberLikeFieldType
{
    public override string Key => "decimal";

    public override string DisplayName => "Liczba dziesiętna";

    protected override string UiType => FieldTypes.DecimalNumber;

    protected override string JsonSchemaType => "number";

    protected override string OptionsSchemaText =>
        """{"type":"object","additionalProperties":false,"properties":{"min":{"type":"number"},"max":{"type":"number"},"scale":{"type":"integer","minimum":0,"maximum":8}}}""";

    protected override string[] OptionNames => ["min", "max", "scale"];

    protected override Result ValidateExtraOptions(FieldNode? options)
    {
        var scale = IntOption(options, "scale", 0, 8);
        return scale.IsFailure ? scale.Error : Result.Success();
    }

    protected override string? CheckValue(decimal value, FieldNode? options)
    {
        var scale = options is null ? 2 : IntOption(options, "scale", 0, 8).Value ?? 2;
        return Math.Abs(value) > 1_000_000_000_000_000m
            ? "Wartość jest zbyt duża."
            : decimal.Round(value, scale) != value ? $"Najwyżej {scale} miejsc po przecinku." : null;
    }
}
