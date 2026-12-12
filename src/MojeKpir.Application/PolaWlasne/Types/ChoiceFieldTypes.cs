using System.Text.RegularExpressions;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne.Types;

/// <summary>Wspólna logika wyboru ze słownika zdefiniowanego w opcjach: <c>{"wartosci":[{"wartosc":"a","etykieta":"A"}]}</c>.</summary>
public abstract partial class ChoiceLikeFieldType : FieldTypeBase
{
    public override FieldSortKind SortKind => FieldSortKind.None;

    protected static IReadOnlyList<FieldOption> Values(FieldNode? options) =>
        Option(options, "wartosci") is { Kind: FieldKind.List } list
            ? [.. list.EnumerateArray().Select(i => new FieldOption(i.GetProperty("wartosc").GetString()!, i.GetProperty("etykieta").GetString()!))]
            : [];

    protected static string ChoiceOptionsSchema(bool multi) =>
        """{"type":"object","additionalProperties":false,"required":["wartosci"],"properties":{"wartosci":{"type":"array","minItems":1,"maxItems":200,"items":{"type":"object","additionalProperties":false,"required":["wartosc","etykieta"],"properties":{"wartosc":{"type":"string","pattern":"^[A-Za-z0-9_.-]{1,64}$"},"etykieta":{"type":"string","maxLength":100}}}}"""
        + (multi ? ""","minItems":{"type":"integer","minimum":1},"maxItems":{"type":"integer","minimum":1}""" : string.Empty) + "}}";

    protected static Result ValidateChoice(FieldNode? options, params string[] extra)
    {
        var known = CheckKnownOptions(options, ["wartosci", .. extra]);
        if (known.IsFailure)
        {
            return known;
        }

        if (Option(options, "wartosci") is not { Kind: FieldKind.List } list || list.GetArrayLength() is 0 or > 200)
        {
            return InvalidOptions("Opcja 'wartosci' jest wymagana (1–200 pozycji słownika).");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in list.EnumerateArray())
        {
            if (item.Kind != FieldKind.Map || item.EnumerateObject().Any(p => p.Name is not ("wartosc" or "etykieta"))
                || !item.TryGetProperty("wartosc", out var v) || v.Kind != FieldKind.Text || !OptionValue().IsMatch(v.GetString()!)
                || !item.TryGetProperty("etykieta", out var l) || l.Kind != FieldKind.Text || l.GetString() is not { Length: > 0 and <= 100 })
            {
                return InvalidOptions("Pozycja słownika: {\"wartosc\":\"a-z0-9_.-\" (do 64 znaków),\"etykieta\":\"…\" (do 100 znaków)}.");
            }

            if (!seen.Add(v.GetString()!))
            {
                return InvalidOptions($"Zduplikowana wartość słownika '{v.GetString()}'.");
            }
        }

        return Result.Success();
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,64}$")]
    private static partial Regex OptionValue();
}

public sealed class ChoiceFieldType : ChoiceLikeFieldType
{
    public override string Key => "choice";

    public override string DisplayName => "Wybór (jedna wartość)";

    public override IReadOnlyList<string> FilterOperators => ["eq"];

    public override FieldSortKind SortKind => FieldSortKind.Text;

    public override string OptionsSchemaJson => (ChoiceOptionsSchema(multi: false));

    public override string ValueSchemaJson(FieldNode? options) =>
        "{\"type\":\"string\",\"enum\":" + FieldNode.Of(Values(options).Select(v => v.Value).ToArray()).ToJson() + "}";

    public override Result ValidateOptions(FieldNode? options, IReferenceResolver references) => ValidateChoice(options);

    public override ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var value = input.Kind == FieldKind.Text ? input.GetString() : null;
        return ValueTask.FromResult(value is not null && Values(context.Options).Any(v => v.Value == value)
            ? Ok(value)
            : (Result<FieldNode>)Invalid("Wartość spoza słownika."));
    }

    public override Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context) =>
        op == "eq" ? new FieldFilterPlan(FieldFilterKind.JsonContains, ContainsValue: FieldNode.Of(raw.Trim())) : UnsupportedFilter(op);

    public override FieldUiHints UiHints(FieldNode? options) => new(FieldTypes.Enum, Options: Values(options));
}

/// <summary>Wybór wielu wartości ze słownika; zapis jako tablica w kolejności słownika (bez duplikatów). Opcje dodatkowe: <c>minItems</c>, <c>maxItems</c>.</summary>
public sealed class MultiChoiceFieldType : ChoiceLikeFieldType
{
    public override string Key => "multichoice";

    public override string DisplayName => "Wybór (wiele wartości)";

    public override IReadOnlyList<string> FilterOperators => ["contains"];

    public override string OptionsSchemaJson => (ChoiceOptionsSchema(multi: true));

    public override string ValueSchemaJson(FieldNode? options) =>
        "{\"type\":\"array\",\"uniqueItems\":true,\"minItems\":1,\"items\":{\"type\":\"string\",\"enum\":" + FieldNode.Of(Values(options).Select(v => v.Value).ToArray()).ToJson() + "}}";

    public override Result ValidateOptions(FieldNode? options, IReferenceResolver references)
    {
        var basic = ValidateChoice(options, "minItems", "maxItems");
        if (basic.IsFailure)
        {
            return basic;
        }

        var min = IntOption(options, "minItems", 1, 200);
        var max = IntOption(options, "maxItems", 1, 200);
        if (min.IsFailure)
        {
            return min.Error;
        }

        if (max.IsFailure)
        {
            return max.Error;
        }

        return min.Value is { } lo && max.Value is { } hi && lo > hi ? InvalidOptions("Opcja 'minItems' nie może być większa niż 'maxItems'.") : Result.Success();
    }

    public override ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (input.Kind != FieldKind.List || input.EnumerateArray().Any(i => i.Kind != FieldKind.Text))
        {
            return ValueTask.FromResult<Result<FieldNode>>(Invalid("Wartość musi być listą tekstów."));
        }

        var chosen = input.EnumerateArray().Select(i => i.GetString()!).ToHashSet(StringComparer.Ordinal);
        var dictionary = Values(context.Options);
        if (chosen.Count == 0 || chosen.Any(c => dictionary.All(v => v.Value != c)))
        {
            return ValueTask.FromResult<Result<FieldNode>>(Invalid("Lista musi zawierać co najmniej jedną wartość i tylko wartości ze słownika."));
        }

        var min = IntOption(context.Options, "minItems", 1, 200).Value ?? 1;
        var max = IntOption(context.Options, "maxItems", 1, 200).Value ?? int.MaxValue;
        if (chosen.Count < min || chosen.Count > max)
        {
            return ValueTask.FromResult<Result<FieldNode>>(Invalid($"Liczba wybranych wartości musi mieścić się w zakresie {min}–{(max == int.MaxValue ? "∞" : max.ToString(System.Globalization.CultureInfo.InvariantCulture))}."));
        }

        return ValueTask.FromResult(Ok(dictionary.Where(v => chosen.Contains(v.Value)).Select(v => v.Value).ToArray()));
    }

    public override Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context) =>
        op == "contains"
            ? new FieldFilterPlan(FieldFilterKind.JsonContains, ContainsValue: FieldNode.Of(new[] { raw.Trim() }))
            : UnsupportedFilter(op);

    public override FieldUiHints UiHints(FieldNode? options) => new("multienum", Options: Values(options));
}
