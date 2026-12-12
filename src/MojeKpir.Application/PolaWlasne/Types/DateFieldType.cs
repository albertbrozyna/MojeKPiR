using System.Globalization;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne.Types;

/// <summary>Data (<see cref="DateOnly"/>) w formacie ISO <c>rrrr-mm-dd</c>; opcje <c>min</c>/<c>max</c> w tym samym formacie.</summary>
public sealed class DateFieldType : FieldTypeBase
{
    private const string Format = "yyyy-MM-dd";

    public override string Key => "date";

    public override string DisplayName => "Data";

    public override IReadOnlyList<string> FilterOperators => ["eq", "gt", "lt"];

    public override FieldSortKind SortKind => FieldSortKind.Text;

    public override string OptionsSchemaJson => (
        """{"type":"object","additionalProperties":false,"properties":{"min":{"type":"string","format":"date"},"max":{"type":"string","format":"date"}}}""");

    public override string ValueSchemaJson(FieldNode? options) => ("""{"type":"string","format":"date"}""");

    public override Result ValidateOptions(FieldNode? options, IReferenceResolver references)
    {
        var known = CheckKnownOptions(options, "min", "max");
        if (known.IsFailure)
        {
            return known;
        }

        foreach (var name in new[] { "min", "max" })
        {
            if (Option(options, name) is { } v && !TryDate(v, out _))
            {
                return InvalidOptions($"Opcja '{name}' musi być datą rrrr-mm-dd.");
            }
        }

        return Min(options) is { } lo && Max(options) is { } hi && lo > hi ? InvalidOptions("Opcja 'min' nie może być późniejsza niż 'max'.") : Result.Success();
    }

    public override ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryDate(input, out var date))
        {
            return ValueTask.FromResult<Result<FieldNode>>(Invalid("Data musi mieć format rrrr-mm-dd."));
        }

        if (Min(context.Options) is { } lo && date < lo)
        {
            return ValueTask.FromResult<Result<FieldNode>>(Invalid($"Data nie może być wcześniejsza niż {lo.ToString(Format, CultureInfo.InvariantCulture)}."));
        }

        return ValueTask.FromResult(Max(context.Options) is { } hi && date > hi
            ? (Result<FieldNode>)Invalid($"Data nie może być późniejsza niż {hi.ToString(Format, CultureInfo.InvariantCulture)}.")
            : Ok(date.ToString(Format, CultureInfo.InvariantCulture)));
    }

    public override Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context)
    {
        if (!DateOnly.TryParseExact(raw.Trim(), Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return Error.Validation("pole_wlasne.filtr", "Wartość filtra musi być datą rrrr-mm-dd.");
        }

        var text = date.ToString(Format, CultureInfo.InvariantCulture);
        return op switch
        {
            "eq" => new FieldFilterPlan(FieldFilterKind.JsonContains, ContainsValue: FieldNode.Of(text)),
            "gt" => new FieldFilterPlan(FieldFilterKind.TextGreater, Text: text),
            "lt" => new FieldFilterPlan(FieldFilterKind.TextLess, Text: text),
            _ => UnsupportedFilter(op),
        };
    }

    public override FieldUiHints UiHints(FieldNode? options) => new(FieldTypes.Date);

    private static bool TryDate(FieldNode value, out DateOnly date)
    {
        date = default;
        return value.Kind == FieldKind.Text
            && DateOnly.TryParseExact(value.GetString(), Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static DateOnly? Min(FieldNode? options) => Option(options, "min") is { } v && TryDate(v, out var d) ? d : null;

    private static DateOnly? Max(FieldNode? options) => Option(options, "max") is { } v && TryDate(v, out var d) ? d : null;
}
