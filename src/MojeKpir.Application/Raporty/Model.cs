using System.Globalization;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty;

/// <summary>Typ parametru raportu (kontrakt API i UI: formularz parametrów budowany z metadanych).</summary>
public enum ReportParameterType
{
    Text = 0,
    Number = 1,
    Bool = 2,
    Date = 3,
    Choice = 4,
}

public sealed record ReportParameterOption(string Value, string Label);

/// <summary>Definicja parametru raportu (jak metadane pola): typ, wymagalność, domyślna wartość i ograniczenia.</summary>
public sealed record ReportParameterDefinition(
    string Name,
    string Label,
    ReportParameterType Type,
    bool Required = false,
    string? Default = null,
    IReadOnlyList<ReportParameterOption>? Options = null,
    int? MaxLength = null,
    decimal? Min = null,
    decimal? Max = null);

/// <summary>Typ kolumny wyniku: steruje formatowaniem eksporterów (kwoty, daty) i wyrównaniem w UI.</summary>
public enum ReportColumnType
{
    Text = 0,
    Whole = 1,
    Number = 2,
    Money = 3,
    Date = 4,
    Bool = 5,
}

public sealed record ReportColumn(string Key, string Label, ReportColumnType Type);

/// <summary>
/// Wynik raportu w postaci tabelarycznej. Komórka to <c>null</c>, <c>string</c>, <c>int</c>, <c>long</c>, <c>decimal</c>, <c>bool</c> albo <see cref="DateOnly"/>
/// (zgodnie z typem kolumny). <see cref="Truncated"/> = osiągnięto limit wierszy (wynik jest niepełny). <see cref="Chart"/> — podpowiedź wykresu dla UI.
/// </summary>
public sealed record ReportResult(
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    bool Truncated = false,
    IReadOnlyList<object?>? Totals = null,
    ReportChart? Chart = null);

/// <summary>Które kolumny pokazać na wykresie: etykieta osi (kolumny łączone) i serie o wspólnej jednostce. Dane są te same co w tabeli.</summary>
public sealed record ReportChart(IReadOnlyList<string> Categories, IReadOnlyList<string> Series);

/// <summary>Zwalidowane i sparsowane wartości parametrów (klucze zgodne z definicjami; brak = <c>null</c>).</summary>
public sealed class ReportParameterValues
{
    public static readonly ReportParameterValues Empty = new(new Dictionary<string, object?>(StringComparer.Ordinal));

    private readonly IReadOnlyDictionary<string, object?> _values;

    internal ReportParameterValues(IReadOnlyDictionary<string, object?> values) => _values = values;

    public string? Text(string name) => _values.GetValueOrDefault(name) as string;

    public decimal? Number(string name) => _values.GetValueOrDefault(name) as decimal?;

    public bool Bool(string name) => _values.GetValueOrDefault(name) as bool? ?? false;

    public DateOnly? Date(string name) => _values.GetValueOrDefault(name) as DateOnly?;

    /// <summary>Wartość w typie parametru.</summary>
    internal object? Value(string name) => _values.GetValueOrDefault(name);

    /// <summary>Wartość parametru typu <see cref="ReportParameterType.Choice"/> (pusta, gdy nie wybrano).</summary>
    public string? Choice(string name) => Text(name);
}

/// <summary>Kontekst wykonania: limit wierszy (ochrona przed DoS) i uprawnienia bieżącego użytkownika.</summary>
public sealed record ReportRunContext(int MaxRows, Func<string, bool> HasPermission);

/// <summary>Walidacja i parsowanie parametrów względem definicji raportu (nieznane klucze, wymagalność, typy, zakresy, słownik).</summary>
public static class ReportParameterBinder
{
    public const int DefaultMaxTextLength = 200;

    public static Result<ReportParameterValues> Bind(IReadOnlyList<ReportParameterDefinition> definitions, IReadOnlyDictionary<string, string?>? raw)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        var input = raw ?? new Dictionary<string, string?>();

        foreach (var key in input.Keys.Where(k => definitions.All(d => !string.Equals(d.Name, k, StringComparison.Ordinal))))
        {
            errors[$"parametry.{key}"] = ["Nieznany parametr raportu."];
        }

        foreach (var definition in definitions)
        {
            var text = input.TryGetValue(definition.Name, out var given) ? given?.Trim() : null;
            if (string.IsNullOrEmpty(text))
            {
                text = definition.Default;
            }

            if (string.IsNullOrEmpty(text))
            {
                if (definition.Required)
                {
                    errors[$"parametry.{definition.Name}"] = ["Parametr jest wymagany."];
                }

                continue;
            }

            var parsed = Parse(definition, text);
            if (parsed.IsFailure)
            {
                errors[$"parametry.{definition.Name}"] = [parsed.Error.Message];
            }
            else
            {
                values[definition.Name] = parsed.Value;
            }
        }

        return errors.Count > 0
            ? Error.Validation("raporty.parametry", "Parametry raportu są niepoprawne.", errors)
            : new ReportParameterValues(values);
    }

    private static Result<object?> Parse(ReportParameterDefinition d, string text)
    {
        switch (d.Type)
        {
            case ReportParameterType.Text:
                return text.Length > (d.MaxLength ?? DefaultMaxTextLength)
                    ? Error.Validation("raporty.parametr", $"Maksymalna długość: {d.MaxLength ?? DefaultMaxTextLength}.")
                    : text;
            case ReportParameterType.Number:
                if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
                {
                    return Error.Validation("raporty.parametr", "Oczekiwano liczby (kropka jako separator dziesiętny).");
                }

                return (d.Min is { } min && number < min) || (d.Max is { } max && number > max)
                    ? Error.Validation("raporty.parametr", $"Wartość spoza zakresu {d.Min}..{d.Max}.")
                    : number;
            case ReportParameterType.Bool:
                return text.ToUpperInvariant() switch
                {
                    "TRUE" or "1" => true,
                    "FALSE" or "0" => false,
                    _ => Error.Validation("raporty.parametr", "Oczekiwano true lub false."),
                };
            case ReportParameterType.Date:
                return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    ? date
                    : Error.Validation("raporty.parametr", "Oczekiwano daty w formacie RRRR-MM-DD.");
            case ReportParameterType.Choice:
                return d.Options?.Any(o => string.Equals(o.Value, text, StringComparison.Ordinal)) == true
                    ? text
                    : Error.Validation("raporty.parametr", "Wartość spoza dozwolonej listy.");
            default:
                return Error.Failure("raporty.parametr_typ", "Nieobsługiwany typ parametru.");
        }
    }
}
