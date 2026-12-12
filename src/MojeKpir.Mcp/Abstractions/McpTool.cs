using System.Text.Json.Nodes;
using MojeKpir.Mcp.Api;

namespace MojeKpir.Mcp.Abstractions;

/// <summary>Rodzaj narzędzia — decyduje o bramce zapisu i wymaganiu potwierdzenia (ADR-052).</summary>
public enum McpToolKind
{
    /// <summary>Tylko odczyt (GET, narzędzia meta). Dostępne zawsze.</summary>
    Read,

    /// <summary>Zapis odwracalny lub korygowalny. Wymaga <c>Mcp:AllowWrite=true</c>.</summary>
    Write,

    /// <summary>Zapis trudny do cofnięcia (usunięcie, zatwierdzenie, zamknięcie). Wymaga <c>AllowWrite</c> i parametru <c>confirm=true</c>.</summary>
    Destructive,
}

/// <summary>Opis narzędzia widoczny dla agenta (nazwa, opis, schemat wejścia) oraz metadane bezpieczeństwa.</summary>
/// <param name="Name">Unikalna nazwa (<c>^[a-z][a-z0-9_]{0,63}$</c>).</param>
/// <param name="Title">Krótki tytuł.</param>
/// <param name="Description">Opis dla agenta: co robi, kiedy użyć, ograniczenia.</param>
/// <param name="InputSchema">Schemat JSON argumentów (<c>type: object</c>).</param>
/// <param name="Kind">Rodzaj (odczyt/zapis/destrukcyjne).</param>
/// <param name="CoversOperations">Operacje REST (<c>"GET /kontrahenci/{id}"</c>) obsługiwane przez narzędzie — do testu pokrycia kontraktu OpenAPI.</param>
public sealed record McpToolDescriptor(
    string Name,
    string Title,
    string Description,
    JsonObject InputSchema,
    McpToolKind Kind,
    IReadOnlyList<string> CoversOperations)
{
    /// <summary>Wynik pochodzi od serwera MCP, nie z bazy — nie jest opakowywany znacznikami danych niezaufanych.</summary>
    public bool TrustedOutput { get; init; }
}

/// <summary>Wynik narzędzia przed opakowaniem (redakcja, limit, znaczniki niezaufanych danych).</summary>
public sealed record McpToolResult(bool IsError, string Text, int? HttpStatus = null)
{
    public static McpToolResult Ok(string text, int? status = null) => new(false, text, status);

    public static McpToolResult Error(string text, int? status = null) => new(true, text, status);
}

/// <summary>Narzędzie MCP. Implementacje nie dotykają bazy ani rdzenia — wyłącznie <see cref="IMojeKpirApi"/>.</summary>
public interface IMcpTool
{
    McpToolDescriptor Descriptor { get; }

    ValueTask<McpToolResult> InvokeAsync(JsonObject arguments, McpToolContext context, CancellationToken cancellationToken);
}

/// <summary>
/// Dostawca narzędzi, odkrywany skanowaniem assembly (jak <c>IEndpoint</c>): nowe narzędzie = nowy plik, bez edycji istniejących.
/// Implementacja musi mieć bezparametrowy konstruktor albo zależności z DI.
/// </summary>
public interface IMcpToolProvider
{
    IEnumerable<IMcpTool> GetTools(McpToolBuildContext context);
}

/// <summary>Kontekst budowy katalogu narzędzi (migawka kontraktu OpenAPI, opcje).</summary>
public sealed record McpToolBuildContext(Catalog.OpenApiSnapshot OpenApi, Configuration.McpOptions Options);

/// <summary>Kontekst wywołania narzędzia.</summary>
public sealed record McpToolContext(IMojeKpirApi Api, Configuration.McpOptions Options, TimeProvider Time);
