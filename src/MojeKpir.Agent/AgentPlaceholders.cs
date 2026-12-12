using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Agent;

/// <summary>
/// Odwołania do wyniku wcześniejszego kroku w argumentach planu: tekst dokładnie w postaci <c>$krok2.id</c> (ścieżka JSON z kropkami).
/// Model nie zna identyfikatorów jeszcze niezapisanych rekordów, więc plan „utwórz kontrahenta i dodaj mu rachunek” używa takich odwołań.
/// </summary>
public static partial class AgentPlaceholders
{
    [GeneratedRegex(@"^\$krok(?<n>[1-9][0-9]{0,2})\.(?<path>[A-Za-z0-9_]+(\.[A-Za-z0-9_]+)*)$")]
    private static partial Regex Pattern();

    public static bool IsPlaceholder(string value) => Pattern().IsMatch(value);

    /// <summary>Numery kroków, od których zależą argumenty.</summary>
    public static IReadOnlyCollection<int> Dependencies(JsonNode? node)
    {
        var result = new SortedSet<int>();
        Walk(node, value =>
        {
            if (Pattern().Match(value) is { Success: true } m)
            {
                result.Add(int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture));
            }
        });
        return result;
    }

    public static Result<JsonObject> Resolve(JsonObject arguments, IReadOnlyList<KrokPlanu> steps)
    {
        var copy = (JsonObject)arguments.DeepClone();
        var error = ResolveNode(copy, steps);
        return error is null ? copy : error;
    }

    private static Error? ResolveNode(JsonNode node, IReadOnlyList<KrokPlanu> steps)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).ToList())
                {
                    if (obj[key] is JsonValue v && v.TryGetValue<string>(out var s) && Pattern().Match(s) is { Success: true } m)
                    {
                        var resolved = Lookup(m, steps, out var error);
                        if (error is not null)
                        {
                            return error;
                        }

                        obj[key] = resolved;
                    }
                    else if (obj[key] is { } child && ResolveNode(child, steps) is { } e)
                    {
                        return e;
                    }
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue v && v.TryGetValue<string>(out var s) && Pattern().Match(s) is { Success: true } m)
                    {
                        var resolved = Lookup(m, steps, out var error);
                        if (error is not null)
                        {
                            return error;
                        }

                        array[i] = resolved;
                    }
                    else if (array[i] is { } child && ResolveNode(child, steps) is { } e)
                    {
                        return e;
                    }
                }

                break;
        }

        return null;
    }

    private static JsonNode? Lookup(Match match, IReadOnlyList<KrokPlanu> steps, out Error? error)
    {
        error = null;
        var n = int.Parse(match.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
        var step = steps.FirstOrDefault(k => k.N == n);
        if (step is not { Status: KrokStatus.Wykonany, Wynik: { } wynik })
        {
            error = Error.Validation("agent.odwolanie", $"Odwołanie do kroku {n}: ten krok nie został wykonany albo nie zwrócił wyniku.");
            return null;
        }

        try
        {
            JsonNode? current = JsonNode.Parse(wynik);
            foreach (var part in match.Groups["path"].Value.Split('.'))
            {
                current = current switch
                {
                    JsonObject o => o.FirstOrDefault(p => string.Equals(p.Key, part, StringComparison.OrdinalIgnoreCase)).Value,
                    JsonArray a when int.TryParse(part, out var idx) && idx >= 0 && idx < a.Count => a[idx],
                    _ => null,
                };
            }

            if (current is JsonValue value)
            {
                return value.DeepClone();
            }
        }
        catch (JsonException)
        {
        }

        error = Error.Validation("agent.odwolanie", $"Odwołanie „{match.Value}” nie wskazuje wartości prostej w wyniku kroku {n}.");
        return null;
    }

    private static void Walk(JsonNode? node, Action<string> onString)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (_, value) in o)
                {
                    Walk(value, onString);
                }

                break;
            case JsonArray a:
                foreach (var item in a)
                {
                    Walk(item, onString);
                }

                break;
            case JsonValue v when v.TryGetValue<string>(out var s):
                onString(s);
                break;
        }
    }
}
