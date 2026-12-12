using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace MojeKpir.Agent;

public enum KrokStatus
{
    /// <summary>Zaproponowany, jeszcze niezatwierdzony.</summary>
    Zaplanowany,

    Zatwierdzony,

    /// <summary>Użytkownik go nie zatwierdził — nigdy nie zostanie wykonany.</summary>
    Pominiety,

    Wykonywany,

    /// <summary>Wykonany; zapis czeka na potwierdzenie użytkownika.</summary>
    Wykonany,

    Blad,

    /// <summary>Wykonanie przerwane wcześniejszym błędem.</summary>
    NieWykonano,

    Cofniety,

    NieCofniety,

    /// <summary>Krok „wykonaj ręcznie” — agent go nie wykonuje.</summary>
    Reczny,
}

/// <summary>Operacja odwrotna wyznaczona przez kompensator (zawsze REST na ścieżkach z kodu serwera, nigdy z modelu).</summary>
public sealed class KompensacjaKroku
{
    public string Metoda { get; set; } = "POST";

    public string Sciezka { get; set; } = string.Empty;

    public JsonNode? Body { get; set; }

    public string Opis { get; set; } = string.Empty;
}

public sealed class KrokPlanu
{
    public int N { get; set; }

    /// <summary>Nazwa narzędzia katalogu MCP; <c>null</c> dla kroku „wykonaj ręcznie” bez narzędzia.</summary>
    public string? Narzedzie { get; set; }

    public JsonObject? Argumenty { get; set; }

    public string Opis { get; set; } = string.Empty;

    public string Efekt { get; set; } = string.Empty;

    public bool Reczny { get; set; }

    public string? PowodReczny { get; set; }

    /// <summary>Czy istnieje kompensator (agent potrafi cofnąć krok).</summary>
    public bool Odwracalny { get; set; }

    public bool Zatwierdzony { get; set; }

    public KrokStatus Status { get; set; }

    public string? KluczIdempotencji { get; set; }

    public int? Http { get; set; }

    /// <summary>Odpowiedź API po redakcji sekretów (obcięta); źródło wartości dla odwołań <c>$krokN.pole</c>.</summary>
    public string? Wynik { get; set; }

    public string? Blad { get; set; }

    public DateTimeOffset? ZakonczonoO { get; set; }

    /// <summary>Stan sprzed zapisu (np. poprzednie wartości rekordu) — wyłącznie wewnętrznie; nie jest zwracany przez API.</summary>
    public JsonNode? ObrazPrzed { get; set; }

    public KompensacjaKroku? Kompensacja { get; set; }

    public string? WynikCofniecia { get; set; }
}

public sealed class PlanAgenta
{
    public string Podsumowanie { get; set; } = string.Empty;

    public List<KrokPlanu> Kroki { get; set; } = [];

    /// <summary>Raport po odrzuceniu: co cofnięto, czego nie dało się cofnąć.</summary>
    public string? RaportCofniecia { get; set; }

    /// <summary>Hash definicji (podsumowanie + kroki bez postępu) — wiąże zatwierdzenie z treścią widzianą przez użytkownika.</summary>
    public string Hash() => AgentJson.Hash(this);
}

public sealed record AgentMessage(string Rola, string Tekst, DateTimeOffset Kiedy, IReadOnlyList<string>? Narzedzia = null);

public sealed class AgentTranscript
{
    public List<AgentMessage> Wiadomosci { get; set; } = [];
}

public static class AgentJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);

    /// <summary>Kanoniczny JSON: klucze obiektów posortowane rekurencyjnie (hash niezależny od kolejności pól).</summary>
    public static string Canonical(JsonNode? node) => Sort(node)?.ToJsonString(Options) ?? "null";

    public static JsonNode? Sort(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sort(p.Value?.DeepClone())))),
        JsonArray a => new JsonArray([.. a.Select(i => Sort(i?.DeepClone()))]),
        _ => node?.DeepClone(),
    };

    /// <summary>Hash definicji planu: pola określające, CO zostanie zrobione (bez statusów, wyników, obrazów sprzed zmian i zatwierdzeń).</summary>
    public static string Hash(PlanAgenta plan)
    {
        var definicja = new JsonObject
        {
            ["podsumowanie"] = plan.Podsumowanie,
            ["kroki"] = new JsonArray([.. plan.Kroki.Select(k => (JsonNode)new JsonObject
            {
                ["n"] = k.N,
                ["narzedzie"] = k.Narzedzie,
                ["argumenty"] = k.Argumenty?.DeepClone(),
                ["opis"] = k.Opis,
                ["efekt"] = k.Efekt,
                ["reczny"] = k.Reczny,
            })]),
        };
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Canonical(definicja))));
    }
}
