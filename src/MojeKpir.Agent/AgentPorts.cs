using System.Text.Json.Nodes;

namespace MojeKpir.Agent;

// ---------- Model (port ILlmClient) ----------

public enum LlmRole
{
    User,
    Assistant,
    Tool,
}

public sealed record LlmToolCall(string Id, string Name, JsonObject Arguments);

public sealed record LlmMessage(LlmRole Role, string? Text, IReadOnlyList<LlmToolCall>? ToolCalls = null, string? ToolCallId = null, string? ToolName = null);

public sealed record LlmToolSpec(string Name, string Description, JsonObject InputSchema);

public sealed record LlmRequest(string System, IReadOnlyList<LlmMessage> Messages, IReadOnlyList<LlmToolSpec> Tools, int MaxOutputTokens);

public sealed record LlmResponse(string? Text, IReadOnlyList<LlmToolCall> ToolCalls, int InputTokens, int OutputTokens);

/// <summary>
/// Port modelu językowego (ADR-058). Domyślny adapter: Ollama (lokalnie). Opcjonalny: Anthropic API (jawnie włączany konfiguracją).
/// Model nigdy nie zatwierdza ani nie wykonuje zapisów — zwraca tylko tekst i wywołania narzędzi, które waliduje serwer.
/// </summary>
public interface ILlmClient
{
    string Provider { get; }

    string Model { get; }

    Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken);
}

// ---------- Narzędzia (port do katalogu MCP wykonywanego przez publiczne REST API jako użytkownik) ----------

public enum AgentToolKind
{
    Read,
    Write,
    Destructive,
}

public sealed record AgentToolInfo(string Name, string Description, AgentToolKind Kind, JsonObject InputSchema, IReadOnlyList<string> Operations);

/// <summary>Wynik wywołania REST/narzędzia: <paramref name="Text"/> po redakcji sekretów i obcięciu; <paramref name="Status"/> = kod HTTP (0 = błąd komunikacji).</summary>
public sealed record AgentApiResult(int Status, string Text)
{
    public bool IsSuccess => Status is >= 200 and < 300;
}

/// <summary>Wywołania REST wykonywane z poświadczeniami zalogowanego użytkownika (bez dodatkowych uprawnień).</summary>
public interface IAgentRestApi
{
    Task<AgentApiResult> SendAsync(string method, string path, JsonNode? body, string? idempotencyKey, CancellationToken cancellationToken);
}

public interface IAgentToolbox : IAgentRestApi
{
    /// <summary>Wyszukuje narzędzia dostępne dla agenta po słowach kluczowych (nazwa, opis).</summary>
    IReadOnlyList<AgentToolInfo> Search(string query, int max);

    AgentToolInfo? Find(string name);

    /// <summary>Wywołuje narzędzie katalogu MCP przez REST jako użytkownik. Zapisy tylko dla narzędzi rodzaju <see cref="AgentToolKind.Write"/>; destrukcyjne nigdy.</summary>
    Task<AgentApiResult> InvokeAsync(string toolName, JsonObject arguments, string? idempotencyKey, CancellationToken cancellationToken);
}

/// <summary>Kontekst wywołań agenta (identyfikator sesji trafia do audytu przez nagłówek User-Agent).</summary>
public sealed class AgentCallContext
{
    public Guid? SessionId { get; set; }
}

// ---------- Kompensacja ----------

/// <summary>
/// Cofanie kroku zapisu (nowy typ = nowa klasa, skan assembly także z pluginów). <see cref="CaptureAsync"/> zapamiętuje stan sprzed zapisu,
/// a <see cref="Plan"/> po sukcesie wyznacza operację odwrotną. Brak kompensatora = krok oznaczony „nieodwracalny automatycznie”.
/// </summary>
public interface IAgentCompensator
{
    /// <summary>Operacja REST obsługiwana przez kompensator, np. <c>PUT /kontrahenci/{id}</c> (wg migawki OpenAPI).</summary>
    string Operacja { get; }

    /// <summary>Gdy <c>true</c>, krok nie zostanie wykonany bez obrazu sprzed zmiany (np. pełny PUT, który nadpisuje dane).</summary>
    bool WymagaObrazuPrzed => false;

    Task<JsonNode?> CaptureAsync(JsonObject arguments, IAgentRestApi api, CancellationToken cancellationToken);

    KompensacjaKroku? Plan(JsonObject arguments, JsonNode? obrazPrzed, JsonNode? odpowiedz);
}
