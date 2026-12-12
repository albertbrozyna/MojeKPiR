using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using MojeKpir.Mcp.Abstractions;
using MojeKpir.Mcp.Safety;

namespace MojeKpir.Mcp.Hosting;

/// <summary>
/// Wspólny potok wywołania narzędzia: bramka zapisu, potwierdzenie operacji destrukcyjnych, limit żądań,
/// obsługa błędów, redakcja sekretów, limit rozmiaru i oznaczenie danych niezaufanych. Jedyne miejsce egzekwowania tych zasad.
/// </summary>
public sealed partial class McpToolInvoker(McpToolRegistry registry, McpToolContext context, SlidingWindowRateLimiter limiter, ILogger<McpToolInvoker> logger)
{
    public bool IsVisible(McpToolDescriptor descriptor) => descriptor.Kind == McpToolKind.Read || context.Options.AllowWrite;

    public async ValueTask<McpToolResult> InvokeAsync(string name, JsonObject arguments, CancellationToken cancellationToken)
    {
        var tool = registry.Find(name);
        if (tool is null)
        {
            return McpToolResult.Error($"Nie ma narzędzia '{name}'.");
        }

        var descriptor = tool.Descriptor;
        if (!IsVisible(descriptor))
        {
            return McpToolResult.Error("Tryb tylko do odczytu: zapisy są wyłączone (Mcp:AllowWrite=false). Właściciel instalacji musi je jawnie włączyć.");
        }

        if (descriptor.Kind == McpToolKind.Destructive && arguments["confirm"]?.GetValueKind() != System.Text.Json.JsonValueKind.True)
        {
            return McpToolResult.Error($"Narzędzie '{name}' jest trudne do cofnięcia. Opisz użytkownikowi skutek, uzyskaj zgodę i wywołaj ponownie z confirm=true.");
        }

        if (!limiter.TryAcquire(out var retryAfter))
        {
            return McpToolResult.Error($"Limit wywołań narzędzi przekroczony. Ponów za {retryAfter.TotalSeconds:0} s i ogranicz liczbę zapytań.");
        }

        arguments.Remove("confirm");
        McpToolResult result;
        try
        {
            result = await tool.InvokeAsync(arguments, context, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            // Treść wyjątku może zawierać adres/nagłówki — do logu trafia tylko typ.
            LogCommunicationFailure(name, exception.GetType().Name);
            result = McpToolResult.Error("Nie można połączyć się z API MojeKPiR (sprawdź Mcp:ApiBaseUrl i czy API działa) lub upłynął limit czasu.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or FormatException or InvalidCastException or OverflowException)
        {
            // Argumenty o niepoprawnym typie (np. liczba zamiast tekstu) to błąd wywołującego, nie awaria; treść wyjątku nie jest zwracana.
            LogCommunicationFailure(name, exception.GetType().Name);
            result = McpToolResult.Error("Niepoprawne argumenty narzędzia: sprawdź typy i format pól wg schematu wejścia.");
        }

        LogCompleted(name, result.IsError, result.HttpStatus);
        return Finalize(descriptor, result);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Narzędzie {Tool}: błąd komunikacji z API ({ExceptionType}).")]
    private partial void LogCommunicationFailure(string tool, string exceptionType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Narzędzie {Tool} zakończone: błąd={IsError}, status={Status}.")]
    private partial void LogCompleted(string tool, bool isError, int? status);

    private McpToolResult Finalize(McpToolDescriptor descriptor, McpToolResult result)
    {
        var text = OutputGuard.Truncate(OutputGuard.Redact(result.Text), context.Options.MaxOutputChars);
        return result with { Text = descriptor.TrustedOutput ? text : OutputGuard.WrapUntrusted(descriptor.Name, result.HttpStatus, text) };
    }
}
