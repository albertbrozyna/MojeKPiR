namespace MojeKpir.Agent;

/// <summary>Opcje agenta (sekcja <c>Agent</c>, ADR-058). Domyślnie wyłączony.</summary>
public sealed class AgentOptions
{
    public const string Section = "Agent";

    /// <summary>Przełącznik funkcji. Domyślnie <c>false</c>: endpointy zwracają 404 <c>agent.wylaczony</c>, a SPA pokazuje stan „agent wyłączony”.</summary>
    public bool Enabled { get; set; }

    /// <summary><c>Ollama</c> (lokalnie, domyślnie) albo <c>Anthropic</c> (zewnętrzne API — dane opuszczają serwer; patrz docs/AGENT.md).</summary>
    public string Provider { get; set; } = "Ollama";

    public OllamaOptions Ollama { get; set; } = new();

    public AnthropicOptions Anthropic { get; set; } = new();

    /// <summary>Adres API aplikacji, przez który agent wykonuje narzędzia (pętla zwrotna). Puste = adres nasłuchu serwera.</summary>
    public string? ApiBaseUrl { get; set; }

    /// <summary>Limit wywołań modelu w jednej turze rozmowy.</summary>
    public int MaxLlmCalls { get; set; } = 10;

    /// <summary>Limit wywołań narzędzi odczytu w jednej turze.</summary>
    public int MaxToolCalls { get; set; } = 12;

    /// <summary>Limit tokenów (wejście + wyjście) zużytych w jednej turze.</summary>
    public int MaxTokensPerTurn { get; set; } = 60_000;

    /// <summary>Limit tokenów wyjściowych pojedynczej odpowiedzi modelu.</summary>
    public int MaxOutputTokens { get; set; } = 2_048;

    /// <summary>Limit czasu jednej tury (sekundy).</summary>
    public int MaxWallTimeSeconds { get; set; } = 180;

    /// <summary>Limit kroków planu.</summary>
    public int MaxPlanSteps { get; set; } = 20;

    public int MaxMessageChars { get; set; } = 4_000;

    /// <summary>Limit znaków wyniku narzędzia przekazywanego modelowi.</summary>
    public int MaxToolResultChars { get; set; } = 12_000;

    /// <summary>Ile ostatnich wiadomości rozmowy trafia do modelu.</summary>
    public int MaxHistoryMessages { get; set; } = 30;

    /// <summary>Retencja sesji w terminalnych stanach (dni od ostatniej aktywności).</summary>
    public int RetentionDays { get; set; } = 30;

    public int MaxSessionsPerUser { get; set; } = 100;

    /// <summary>Limit wiadomości do agenta na użytkownika na minutę (okno przesuwne; 0 = bez limitu).</summary>
    public int RateLimitPerMinute { get; set; } = 20;

    public string RetentionCron { get; set; } = "0 30 3 * * ?";

    /// <summary>Narzędzia niedostępne dla agenta (ponad wykluczenia MCP): pliki i ścieżki lokalne.</summary>
    public List<string> ExcludedTools { get; set; } = ["attachment_upload", "attachment_download"];
}

public sealed class OllamaOptions
{
    public string BaseUrl { get; set; } = "http://localhost:11434";

    public string Model { get; set; } = "qwen2.5:14b-instruct";

    /// <summary>Okno kontekstu przekazywane do Ollamy (<c>num_ctx</c>); 0 = domyślne modelu.</summary>
    public int NumCtx { get; set; } = 16_384;

    public int TimeoutSeconds { get; set; } = 170;
}

public sealed class AnthropicOptions
{
    /// <summary>Klucz wyłącznie z konfiguracji/sekretów (zmienna <c>Agent__Anthropic__ApiKey</c>); nigdy w repo ani logach.</summary>
    public string? ApiKey { get; set; }

    public string BaseUrl { get; set; } = "https://api.anthropic.com";

    public string Model { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 170;
}
