namespace MojeKpir.Mcp.Configuration;

/// <summary>Opcje serwera MCP (sekcja <c>Mcp</c>). Sekrety wyłącznie ze zmiennych środowiskowych / menedżera sekretów.</summary>
public sealed class McpOptions
{
    public const string Section = "Mcp";

    /// <summary>Adres bazowy API (bez <c>/api/v1</c>).</summary>
    public string ApiBaseUrl { get; set; } = "http://localhost:8080";

    /// <summary>Klucz API (<c>X-Api-Key</c>). Nigdy nie jest logowany ani zwracany w narzędziach.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Token dostępu użytkownika (<c>Authorization: Bearer</c>), alternatywa dla klucza API.</summary>
    public string? AccessToken { get; set; }

    /// <summary>Język komunikatów API (<c>Accept-Language</c>, ADR-064), np. <c>en</c>. Puste = język konta/firmy.</summary>
    public string? Language { get; set; }

    /// <summary>Domyślnie <c>false</c>: serwer jest tylko do odczytu. Włączenie dopuszcza narzędzia zapisu.</summary>
    public bool AllowWrite { get; set; }

    /// <summary>Limit znaków wyniku narzędzia (reszta jest obcinana z adnotacją).</summary>
    public int MaxOutputChars { get; set; } = 60_000;

    /// <summary>Limit rozmiaru przesyłanego pliku (bajty).</summary>
    public long MaxUploadBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>Limit rozmiaru pliku zwracanego jako base64 (bajty).</summary>
    public long MaxDownloadBytes { get; set; } = 1024 * 1024;

    /// <summary>Katalogi, z których wolno wczytać plik po ścieżce (<c>path</c>). Puste = tylko <c>contentBase64</c>.</summary>
    public List<string> UploadRoots { get; set; } = [];

    /// <summary>Limit wywołań narzędzi na minutę (okno przesuwne); 0 = bez limitu.</summary>
    public int RateLimitPerMinute { get; set; } = 120;

    /// <summary>Limit czasu pojedynczego żądania do API.</summary>
    public int RequestTimeoutSeconds { get; set; } = 60;

    /// <summary>Dodatkowe assembly (ścieżki do DLL) z implementacjami <c>IMcpToolProvider</c> (pluginy narzędzi). Domyślnie żadne.</summary>
    public List<string> ToolAssemblies { get; set; } = [];

    /// <summary>Nazwy narzędzi wyłączonych konfiguracją.</summary>
    public List<string> DisabledTools { get; set; } = [];

    /// <summary>Transport hosta: <c>stdio</c> (domyślny) lub <c>http</c> (streamable HTTP).</summary>
    public string Transport { get; set; } = "stdio";
}
