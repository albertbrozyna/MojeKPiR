using System.Globalization;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.SharedKernel.Money;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne.Types;

/// <summary>
/// Kwota z walutą. Wejście: <c>{"kwota":"12.50","waluta":"PLN"}</c> (kwota jako tekst lub liczba). Zapis: kwota jako tekst z liczbą miejsc
/// właściwą dla waluty (decimal, nie double). Opcje: <c>waluty</c> (lista dozwolonych kodów), <c>min</c>/<c>max</c> kwoty.
/// </summary>
public sealed class MoneyFieldType : FieldTypeBase
{
    public override string Key => "money";

    public override string DisplayName => "Kwota z walutą";

    /// <summary>Porównania dotyczą samej kwoty (bez przeliczania walut).</summary>
    public override IReadOnlyList<string> FilterOperators => ["gt", "lt"];

    public override FieldSortKind SortKind => FieldSortKind.MoneyAmount;

    public override string OptionsSchemaJson => (
        """{"type":"object","additionalProperties":false,"properties":{"waluty":{"type":"array","items":{"type":"string","pattern":"^[A-Z]{3}$"},"minItems":1},"min":{"type":"number"},"max":{"type":"number"}}}""");

    public override string ValueSchemaJson(FieldNode? options) => (
        """{"type":"object","required":["kwota","waluta"],"additionalProperties":false,"properties":{"kwota":{"type":"string","pattern":"^-?[0-9]+(\\.[0-9]+)?$"},"waluta":{"type":"string","pattern":"^[A-Z]{3}$"}}}""");

    public override Result ValidateOptions(FieldNode? options, IReferenceResolver references)
    {
        var known = CheckKnownOptions(options, "waluty", "min", "max");
        if (known.IsFailure)
        {
            return known;
        }

        if (Option(options, "waluty") is { } currencies)
        {
            if (currencies.Kind != FieldKind.List || currencies.GetArrayLength() is 0 or > 20
                || currencies.EnumerateArray().Any(c => c.Kind != FieldKind.Text || Waluta.Create(c.GetString()).IsFailure))
            {
                return InvalidOptions("Opcja 'waluty' musi być niepustą listą obsługiwanych kodów walut.");
            }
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

        return min.Value is { } lo && max.Value is { } hi && lo > hi ? InvalidOptions("Opcja 'min' nie może być większa niż 'max'.") : Result.Success();
    }

    public override ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = Normalize(input, context.Options);
        return ValueTask.FromResult(result);
    }

    public override Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context)
    {
        if (op is not ("gt" or "lt"))
        {
            return UnsupportedFilter(op);
        }

        if (!TryDecimal(raw.Trim(), out var value))
        {
            return Error.Validation("pole_wlasne.filtr", "Wartość filtra musi być kwotą (liczbą).");
        }

        return new FieldFilterPlan(op == "gt" ? FieldFilterKind.NumberGreater : FieldFilterKind.NumberLess, Number: value, SubKey: "kwota");
    }

    public override FieldUiHints UiHints(FieldNode? options) => new(
        FieldTypes.Money, Min: DecimalOption(options, "min").Value, Max: DecimalOption(options, "max").Value,
        Options: Option(options, "waluty") is { Kind: FieldKind.List } list
            ? [.. list.EnumerateArray().Select(c => new FieldOption(c.GetString()!, c.GetString()!))]
            : null);

    private static Result<FieldNode> Normalize(FieldNode input, FieldNode? options)
    {
        if (input.Kind != FieldKind.Map
            || !input.TryGetProperty("kwota", out var amountElement) || !input.TryGetProperty("waluta", out var currencyElement)
            || currencyElement.Kind != FieldKind.Text || input.EnumerateObject().Count != 2)
        {
            return Invalid("Kwota musi mieć postać {\"kwota\":\"12.50\",\"waluta\":\"PLN\"}.");
        }

        var currency = Waluta.Create(currencyElement.GetString());
        if (currency.IsFailure)
        {
            return Invalid(currency.Error.Message);
        }

        if (!TryDecimal(amountElement, out var amount))
        {
            return Invalid("Kwota musi być liczbą.");
        }

        var places = currency.Value.MiejscaDziesietne;
        if (decimal.Round(amount, places) != amount)
        {
            return Invalid($"Waluta {currency.Value.Kod} dopuszcza najwyżej {places} miejsc po przecinku.");
        }

        if (Option(options, "waluty") is { } allowed && !allowed.EnumerateArray().Any(c => c.GetString() == currency.Value.Kod))
        {
            return Invalid($"Waluta {currency.Value.Kod} nie jest dozwolona dla tego pola.");
        }

        var money = Money.Create(amount, currency.Value);
        if (DecimalOption(options, "min").Value is { } lo && money.Amount < lo)
        {
            return Invalid($"Kwota nie może być mniejsza niż {lo.ToString(CultureInfo.InvariantCulture)}.");
        }

        if (DecimalOption(options, "max").Value is { } hi && money.Amount > hi)
        {
            return Invalid($"Kwota nie może być większa niż {hi.ToString(CultureInfo.InvariantCulture)}.");
        }

        return Ok(new Dictionary<string, string>
        {
            ["kwota"] = money.Amount.ToString("F" + places.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture),
            ["waluta"] = money.Currency.Kod,
        });
    }
}
