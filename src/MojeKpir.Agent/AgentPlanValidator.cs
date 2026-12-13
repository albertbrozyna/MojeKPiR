using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Agent;

/// <summary>Krok zaproponowany przez model (nieufne dane — zawsze przechodzi <see cref="AgentPlanValidator"/>).</summary>
public sealed record ProponowanyKrok(string? Narzedzie, JsonObject? Argumenty, string? Opis, string? Efekt);

/// <summary>
/// Walidacja planu po stronie serwera względem katalogu narzędzi: nazwa narzędzia, rodzaj (zapis, nie odczyt/destrukcyjne),
/// schemat argumentów, odwołania do wcześniejszych kroków, limity. Wywoływana przy budowie planu, edycji kroku i tuż przed wykonaniem.
/// </summary>
internal sealed class AgentPlanValidator(IAgentToolbox toolbox, IEnumerable<IAgentCompensator> compensators, IOptions<AgentOptions> options)
{
    public const int MaxArgumentChars = 16_000;
    public const int MaxTextChars = 600;

    private readonly Dictionary<string, IAgentCompensator> _compensators = compensators.GroupBy(c => c.Operacja, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    public Result<PlanAgenta> Build(string? podsumowanie, IReadOnlyList<ProponowanyKrok> kroki)
    {
        var max = options.Value.MaxPlanSteps;
        if (kroki.Count == 0 || kroki.Count > max)
        {
            return Error.Validation("agent.plan_kroki", $"Plan musi mieć 1–{max} kroków.");
        }

        if (string.IsNullOrWhiteSpace(podsumowanie) || podsumowanie.Length > MaxTextChars * 2)
        {
            return Error.Validation("agent.plan_podsumowanie", "Plan wymaga podsumowania (do 1200 znaków).");
        }

        var plan = new PlanAgenta { Podsumowanie = podsumowanie.Trim() };
        foreach (var (krok, index) in kroki.Select((k, i) => (k, i)))
        {
            var n = index + 1;
            var wynik = Zbuduj(krok, n, plan.Kroki);
            if (wynik.IsFailure)
            {
                return Error.Validation("agent.plan_krok", $"Krok {n}: {wynik.Error.Message}");
            }

            plan.Kroki.Add(wynik.Value);
        }

        return plan;
    }

    /// <summary>Waliduje (ponownie) gotowy krok, np. po edycji argumentów lub tuż przed wykonaniem.</summary>
    public Result<KrokPlanu> Revalidate(KrokPlanu krok, IReadOnlyList<KrokPlanu> poprzednie)
    {
        var wynik = Zbuduj(new ProponowanyKrok(krok.Reczny && krok.Narzedzie is null ? null : krok.Narzedzie, krok.Argumenty, krok.Opis, krok.Efekt), krok.N, poprzednie);
        if (wynik.IsFailure)
        {
            return wynik;
        }

        // Rodzaj „ręczny” mógł zostać ustawiony wcześniej (np. krok bez narzędzia); nie wolno go „odręcznić”.
        if (krok.Reczny && !wynik.Value.Reczny)
        {
            wynik.Value.Reczny = true;
            wynik.Value.PowodReczny = krok.PowodReczny;
        }

        return wynik;
    }

    private Result<KrokPlanu> Zbuduj(ProponowanyKrok krok, int n, IReadOnlyList<KrokPlanu> poprzednie)
    {
        var opis = krok.Opis?.Trim();
        var efekt = krok.Efekt?.Trim();
        if (string.IsNullOrEmpty(opis) || opis.Length > MaxTextChars || string.IsNullOrEmpty(efekt) || efekt.Length > MaxTextChars)
        {
            return Error.Validation("agent.krok_opis", $"Opis i oczekiwany skutek są wymagane (do {MaxTextChars} znaków).");
        }

        var wynik = new KrokPlanu { N = n, Opis = opis, Efekt = efekt, Status = KrokStatus.Zaplanowany };
        if (string.IsNullOrWhiteSpace(krok.Narzedzie))
        {
            wynik.Reczny = true;
            wynik.PowodReczny = "Krok bez narzędzia: wykonaj ręcznie w aplikacji.";
            wynik.Status = KrokStatus.Reczny;
            return wynik;
        }

        if (toolbox.Find(krok.Narzedzie) is not { } narzedzie)
        {
            return Error.Validation("agent.krok_narzedzie", $"Narzędzie „{krok.Narzedzie}” nie istnieje lub jest niedostępne dla agenta. Użyj find_tools.");
        }

        if (narzedzie.Kind == AgentToolKind.Read)
        {
            return Error.Validation("agent.krok_odczyt", $"„{krok.Narzedzie}” to odczyt. Odczyty wykonuj od razu (call_read_tool), w planie są tylko zapisy.");
        }

        var args = krok.Argumenty ?? [];
        if (args.ToJsonString().Length > MaxArgumentChars)
        {
            return Error.Validation("agent.krok_argumenty", "Argumenty są zbyt duże.");
        }

        var blad = AgentSchema.Validate(narzedzie.InputSchema, args);
        if (blad is not null)
        {
            return Error.Validation("agent.krok_argumenty", blad);
        }

        foreach (var zaleznosc in AgentPlaceholders.Dependencies(args))
        {
            if (zaleznosc >= n || poprzednie.FirstOrDefault(k => k.N == zaleznosc) is not { Reczny: false, Narzedzie: not null })
            {
                return Error.Validation("agent.odwolanie", $"Odwołanie do kroku {zaleznosc} jest niepoprawne (dozwolone tylko do wcześniejszych kroków zapisu).");
            }
        }

        wynik.Narzedzie = narzedzie.Name;
        wynik.Argumenty = (JsonObject)args.DeepClone();
        if (narzedzie.Kind == AgentToolKind.Destructive)
        {
            wynik.Reczny = true;
            wynik.PowodReczny = "Operacja trudna do cofnięcia (usunięcie, archiwizacja, zatwierdzenie, zmiana osi czasu): agent jej nie wykonuje. Wykonaj ręcznie w aplikacji.";
            wynik.Status = KrokStatus.Reczny;
            return wynik;
        }

        wynik.Odwracalny = narzedzie.Operations.Count > 0 && _compensators.ContainsKey(narzedzie.Operations[0]);
        return wynik;
    }

    public IAgentCompensator? CompensatorFor(AgentToolInfo tool) =>
        tool.Operations.Count > 0 && _compensators.TryGetValue(tool.Operations[0], out var c) ? c : null;
}

/// <summary>Płytka walidacja argumentów względem schematu wejścia narzędzia (głębsza walidacja i tak należy do API).</summary>
internal static class AgentSchema
{
    public static string? Validate(JsonObject schema, JsonObject args)
    {
        var properties = schema["properties"] as JsonObject ?? [];
        if (args.ContainsKey("confirm"))
        {
            return "Argument „confirm” jest zabroniony w planie — zgodę wyraża użytkownik przez zatwierdzenie kroku.";
        }

        foreach (var (key, value) in args)
        {
            if (!properties.TryGetPropertyValue(key, out var property))
            {
                return $"Nieznany argument „{key}”. Dozwolone: {string.Join(", ", properties.Select(p => p.Key).Where(k => k != "confirm"))}.";
            }

            if (key == "idempotencyKey")
            {
                return "Klucz idempotencji nadaje serwer — nie podawaj „idempotencyKey”.";
            }

            if (property is JsonObject def && value is not null && TypeError(def, value) is { } error)
            {
                return $"Argument „{key}”: {error}";
            }
        }

        foreach (var required in schema["required"] as JsonArray ?? [])
        {
            var name = required?.GetValue<string>();
            if (name is not null and not "confirm" && (!args.ContainsKey(name) || args[name] is null))
            {
                return $"Brak wymaganego argumentu „{name}”.";
            }
        }

        return null;
    }

    private static string? TypeError(JsonObject definition, JsonNode value)
    {
        var type = definition["type"]?.GetValue<string>();
        var kind = value.GetValueKind();
        var placeholder = kind == JsonValueKind.String && AgentPlaceholders.IsPlaceholder(value.GetValue<string>());
        if (placeholder)
        {
            return null;
        }

        var ok = type switch
        {
            "string" => kind == JsonValueKind.String,
            "integer" or "number" => kind == JsonValueKind.Number,
            "boolean" => kind is JsonValueKind.True or JsonValueKind.False,
            "object" => kind == JsonValueKind.Object,
            "array" => kind == JsonValueKind.Array,
            _ => true,
        };
        return ok ? null : $"oczekiwano typu {type}.";
    }
}
