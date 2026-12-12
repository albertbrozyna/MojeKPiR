using System.Text.Json.Nodes;
using MojeKpir.Mcp.Abstractions;
using MojeKpir.Mcp.Api;
using MojeKpir.Mcp.Catalog;
using MojeKpir.Mcp.Configuration;
using MojeKpir.Mcp.Hosting;
using MojeKpir.Mcp.Safety;
using Microsoft.Extensions.Logging.Abstractions;

namespace MojeKpir.Mcp.Tests;

/// <summary>Zarejestrowane wywołanie atrapy API.</summary>
public sealed record ApiCall(HttpMethod Method, string Path, IReadOnlyDictionary<string, string>? Query, JsonNode? Body, string? IdempotencyKey);

/// <summary>Atrapa <see cref="IMojeKpirApi"/>: zapisuje wywołania i zwraca odpowiedź z funkcji.</summary>
public sealed class FakeApi(Func<ApiCall, ApiResponse>? responder = null) : IMojeKpirApi
{
    public List<ApiCall> Calls { get; } = [];

    public List<(string Path, IReadOnlyDictionary<string, string> Fields, string FileName, byte[] Content)> Uploads { get; } = [];

    public Func<ApiCall, ApiResponse> Responder { get; set; } = responder ?? (_ => Json(200, "{}"));

    public static ApiResponse Json(int status, string json) => new(status, "application/json", System.Text.Encoding.UTF8.GetBytes(json));

    public Task<ApiResponse> SendAsync(HttpMethod method, string path, IReadOnlyDictionary<string, string>? query, JsonNode? body, string? idempotencyKey, CancellationToken cancellationToken)
    {
        var call = new ApiCall(method, path, query, body, idempotencyKey);
        Calls.Add(call);
        return Task.FromResult(Responder(call));
    }

    public Task<ApiResponse> SendMultipartAsync(string path, IReadOnlyDictionary<string, string> fields, string fileField, string fileName, string contentType, byte[] content, CancellationToken cancellationToken)
    {
        Uploads.Add((path, fields, fileName, content));
        return Task.FromResult(Json(201, "{\"id\":\"00000000-0000-0000-0000-000000000001\"}"));
    }
}

/// <summary>Składa rejestr, kontekst i invoker na potrzeby testów.</summary>
public static class McpTestHost
{
    public static McpToolRegistry Registry(McpOptions? options = null) =>
        new(McpToolRegistry.DiscoverProviders([typeof(McpToolRegistry).Assembly]), OpenApiSnapshot.LoadEmbedded(), options ?? new McpOptions());

    public static McpToolInvoker Invoker(IMojeKpirApi api, McpOptions options, TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        return new McpToolInvoker(
            Registry(options),
            new McpToolContext(api, options, time),
            new SlidingWindowRateLimiter(options.RateLimitPerMinute, time),
            NullLogger<McpToolInvoker>.Instance);
    }

    public static async Task<McpToolResult> CallAsync(McpToolInvoker invoker, string tool, string argumentsJson = "{}") =>
        await invoker.InvokeAsync(tool, (JsonObject)JsonNode.Parse(argumentsJson)!, TestContext.Current.CancellationToken);
}
