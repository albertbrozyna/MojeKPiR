using System.Globalization;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Domain.PolaWlasne;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana.Encje;

/// <summary>Pola własne jako kolumny wymiany (<c>pw.klucz</c>), wspólne dla encji; pola wrażliwe i referencje są pominięte.</summary>
internal static class PolaWlasneWymiany
{
    private const string Prefiks = "pw.";

    public static IEnumerable<ExchangeField> Kolumny(IReadOnlyList<DefinicjaPola> definicje) => definicje
        .Where(d => !d.Wrazliwe && d.Typ != "reference")
        .OrderBy(d => d.Kolejnosc).ThenBy(d => d.Klucz, StringComparer.Ordinal)
        .Select(d => new ExchangeField(Prefiks + d.Klucz, d.Etykieta, TypeOf(d.Typ), d.Wymagane, Custom: true, Hint: HintOf(d.Typ)));

    public static Dictionary<string, FieldNode> Czytaj(IReadOnlyList<DefinicjaPola> definicje, IReadOnlyDictionary<string, string?> wiersz, OpcjeFormatu opcje, List<ExchangeIssue> problemy)
    {
        var wynik = new Dictionary<string, FieldNode>(StringComparer.Ordinal);
        var wgKlucza = definicje.ToDictionary(d => d.Klucz, StringComparer.Ordinal);
        foreach (var (klucz, tekst) in wiersz.Where(p => p.Key.StartsWith(Prefiks, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(p.Value)))
        {
            var pole = klucz[Prefiks.Length..];
            if (!wgKlucza.TryGetValue(pole, out var def) || def.Wrazliwe || def.Typ == "reference")
            {
                problemy.Add(new(klucz, "wymiana.pole_nieznane", "Nieznane albo niedostępne w wymianie pole własne."));
                continue;
            }

            var wartosc = ToNode(def, tekst!.Trim(), opcje);
            if (wartosc.IsFailure)
            {
                problemy.Add(new(klucz, "wymiana.wartosc", wartosc.Error.Message));
            }
            else
            {
                wynik[pole] = wartosc.Value;
            }
        }

        return wynik;
    }

    public static object? Wartosc(IReadOnlyDictionary<string, FieldNode>? pw, ExchangeField column) =>
        pw is not null && pw.TryGetValue(column.Key[Prefiks.Length..], out var node)
            ? column.Type switch
            {
                ExchangeFieldType.Bool => node.Kind is FieldKind.True or FieldKind.False ? node.GetBoolean() : null,
                ExchangeFieldType.Number => node.TryGetDecimal(out var d) ? d : null,
                ExchangeFieldType.Date => DateOnly.TryParseExact(node.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null,
                _ => FromNode(node),
            }
            : null;

    private static ExchangeFieldType TypeOf(string type) => type switch
    {
        "bool" => ExchangeFieldType.Bool,
        "date" => ExchangeFieldType.Date,
        "integer" or "decimal" => ExchangeFieldType.Number,
        _ => ExchangeFieldType.Text,
    };

    private static string? HintOf(string type) => type switch
    {
        "money" => "Kwota i waluta, np. 12,50 PLN.",
        "multichoice" => "Wartości rozdzielone znakiem |.",
        _ => null,
    };

    private static Result<FieldNode> ToNode(DefinicjaPola def, string raw, OpcjeFormatu options)
    {
        switch (def.Typ)
        {
            case "bool":
                return ExchangeValues.ParseBool(raw) is { } b ? FieldNode.From(b) : Error.Validation("wymiana.wartosc", "Oczekiwano tak/nie (true/false, 1/0).");
            case "integer":
            case "decimal":
                return ExchangeValues.ParseDecimal(raw, options) is { } d ? FieldNode.From(d) : Error.Validation("wymiana.wartosc", "Oczekiwano liczby.");
            case "date":
                return ExchangeValues.ParseDate(raw, options) is { } date
                    ? FieldNode.From(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                    : Error.Validation("wymiana.wartosc", $"Oczekiwano daty w formacie {options.FormatDaty}.");
            case "money":
                var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length != 2 || parts[1].Length != 3 || ExchangeValues.ParseDecimal(parts[0], options) is not { } amount)
                {
                    return Error.Validation("wymiana.wartosc", "Oczekiwano kwoty z walutą, np. 12,50 PLN.");
                }

                return FieldNode.Map([new("kwota", FieldNode.From(amount.ToString(CultureInfo.InvariantCulture))), new("waluta", FieldNode.From(parts[1].ToUpperInvariant()))]);
            case "multichoice":
                return FieldNode.List(raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(FieldNode.From));
            default:
                return FieldNode.From(raw);
        }
    }

    private static string? FromNode(FieldNode node)
    {
        switch (node.Kind)
        {
            case FieldKind.Null:
                return null;
            case FieldKind.True:
                return "true";
            case FieldKind.False:
                return "false";
            case FieldKind.List:
                return string.Join('|', node.EnumerateArray().Select(FromNode));
            case FieldKind.Map:
                return node.TryGetProperty("kwota", out var k) && node.TryGetProperty("waluta", out var w) ? $"{k.GetString()} {w.GetString()}" : node.ToJson();
            case FieldKind.Number:
                return node.TryGetDecimal(out var d) ? d.ToString(CultureInfo.InvariantCulture) : node.ToJson();
            default:
                return node.GetString();
        }
    }
}
