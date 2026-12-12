using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;
using MojeKpir.Api.Bff;
using MojeKpir.Agent;
using MojeKpir.Mcp.Abstractions;
using MojeKpir.Mcp.Api;
using MojeKpir.Mcp.Catalog;
using MojeKpir.Mcp.Configuration;
using MojeKpir.Mcp.Hosting;
using MojeKpir.Mcp.Safety;

namespace MojeKpir.Api.Agent;

/// <summary>Skąd agent wywołuje REST aplikacji. Domyślnie pętla zwrotna do własnego serwera; testy podstawiają host testowy.</summary>
public interface IAgentApiTransport
{
    /// <summary>Nowy klient HTTP z adresem bazowym serwera (bez nagłówków uwierzytelniających — dodaje je <see cref="AgentRestClient"/>).</summary>
    HttpClient CreateClient();
}

internal sealed class LoopbackAgentApiTransport(IServer server, IOptions<AgentOptions> options) : IAgentApiTransport
{
    private static readonly SocketsHttpHandler Shared = new() { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(2) };

    public HttpClient CreateClient()
    {
        var address = options.Value.ApiBaseUrl
            ?? server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault()
            ?? throw new InvalidOperationException("Brak adresu API dla agenta: ustaw Agent:ApiBaseUrl.");
        var uri = address.Replace("[::]", "127.0.0.1", StringComparison.Ordinal).Replace("0.0.0.0", "127.0.0.1", StringComparison.Ordinal).Replace("://+", "://127.0.0.1", StringComparison.Ordinal).Replace("://*", "://127.0.0.1", StringComparison.Ordinal);
        return new HttpClient(Shared, disposeHandler: false) { BaseAddress = new Uri(uri), Timeout = TimeSpan.FromSeconds(Math.Max(30, options.Value.MaxWallTimeSeconds)) };
    }
}

/// <summary>
/// Klient REST agenta: przekazuje poświadczenia bieżącego żądania zalogowanego użytkownika (Bearer albo ciasteczko sesji z nagłówkiem CSRF) —
/// agent nie ma żadnych własnych uprawnień, a każde wywołanie przechodzi pełny potok API (authz, tenant, RLS, step-up, audyt).
/// Identyfikator sesji agenta trafia do audytu przez User-Agent.
/// </summary>
internal sealed class AgentRestClient(IAgentApiTransport transport, IHttpContextAccessor accessor, AgentCallContext callContext) : IMojeKpirApi
{
    public const string AgentUserAgentPrefix = "MojeKpir-Agent/1.0";

    public Task<ApiResponse> SendAsync(HttpMethod method, string path, IReadOnlyDictionary<string, string>? query, JsonNode? body, string? idempotencyKey, CancellationToken cancellationToken)
    {
        var uri = MojeKpirApiClient.ApiPrefix + (path.StartsWith('/') ? path : "/" + path);
        if (query is { Count: > 0 })
        {
            uri += "?" + string.Join('&', query.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
        }

        var request = new HttpRequestMessage(method, uri);
        if (!string.IsNullOrEmpty(idempotencyKey))
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        return ExecuteAsync(request, cancellationToken);
    }

    public Task<ApiResponse> SendMultipartAsync(string path, IReadOnlyDictionary<string, string> fields, string fileField, string fileName, string contentType, byte[] content, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Agent nie przesyła plików.");

    private async Task<ApiResponse> ExecuteAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var client = transport.CreateClient();
        using (request)
        {
            var incoming = accessor.HttpContext?.Request.Headers;
            if (incoming is not null)
            {
                if (incoming.Authorization.Count > 0)
                {
                    request.Headers.TryAddWithoutValidation("Authorization", incoming.Authorization.ToString());
                }
                else if (incoming.Cookie.Count > 0)
                {
                    request.Headers.TryAddWithoutValidation("Cookie", incoming.Cookie.ToString());
                    if (incoming.TryGetValue(SessionCookieDefaults.CsrfHeader, out var csrf))
                    {
                        request.Headers.TryAddWithoutValidation(SessionCookieDefaults.CsrfHeader, csrf.ToString());
                    }
                }
            }

            var agent = callContext.SessionId is { } id ? $"{AgentUserAgentPrefix} (sesja={id:N})" : AgentUserAgentPrefix;
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("MojeKpir-Agent", "1.0"));
            request.Headers.UserAgent.Clear();
            request.Headers.TryAddWithoutValidation("User-Agent", agent);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return new ApiResponse((int)response.StatusCode, response.Content.Headers.ContentType?.ToString(), bytes);
        }
    }
}

/// <summary>Katalog narzędzi MCP współdzielony z agentem (jedno źródło prawdy z serwerem MCP), bez narzędzi wykluczonych konfiguracją.</summary>
internal sealed class AgentToolCatalog
{
    private readonly Dictionary<string, IMcpTool> _tools;
    private readonly McpOptions _mcp = new();

    public AgentToolCatalog(IOptions<AgentOptions> options)
    {
        var excluded = options.Value.ExcludedTools.ToHashSet(StringComparer.Ordinal);
        var snapshot = OpenApiSnapshot.LoadEmbedded();
        var registry = new McpToolRegistry(McpToolRegistry.DiscoverProviders([typeof(McpToolRegistry).Assembly]), snapshot, _mcp);
        _tools = registry.Tools.Where(t => !excluded.Contains(t.Descriptor.Name)).ToDictionary(t => t.Descriptor.Name, StringComparer.Ordinal);
    }

    public McpOptions McpOptions => _mcp;

    public IMcpTool? Find(string name) => _tools.GetValueOrDefault(name);

    public IReadOnlyCollection<IMcpTool> All => _tools.Values;
}

internal sealed class AgentToolbox(AgentToolCatalog catalog, IMojeKpirApi api, TimeProvider time) : IAgentToolbox
{
    private const int MaxResultChars = 60_000;

    private static AgentToolInfo Info(IMcpTool tool) => new(
        tool.Descriptor.Name, tool.Descriptor.Description,
        tool.Descriptor.Kind switch { McpToolKind.Read => AgentToolKind.Read, McpToolKind.Write => AgentToolKind.Write, _ => AgentToolKind.Destructive },
        tool.Descriptor.InputSchema, tool.Descriptor.CoversOperations);

    public AgentToolInfo? Find(string name) => catalog.Find(name) is { } t ? Info(t) : null;

    public IReadOnlyList<AgentToolInfo> Search(string query, int max)
    {
        var words = query.ToLowerInvariant().Split([' ', ',', ';', '_', '-', '/'], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 2).Take(8).ToList();
        if (words.Count == 0)
        {
            return [];
        }

        return
        [
            .. catalog.All
                .Select(t => (Tool: t, Score: words.Sum(w => (t.Descriptor.Name.Contains(w, StringComparison.OrdinalIgnoreCase) ? 3 : 0) + (t.Descriptor.Description.Contains(w, StringComparison.OrdinalIgnoreCase) ? 1 : 0))))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score).ThenBy(x => x.Tool.Descriptor.Name, StringComparer.Ordinal)
                .Take(max)
                .Select(x => Info(x.Tool)),
        ];
    }

    public async Task<AgentApiResult> InvokeAsync(string toolName, JsonObject arguments, string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (catalog.Find(toolName) is not { } tool || tool.Descriptor.Kind == McpToolKind.Destructive)
        {
            return new AgentApiResult(0, "Narzędzie niedostępne dla agenta.");
        }

        if (idempotencyKey is not null && tool.Descriptor.InputSchema["properties"] is JsonObject properties && properties.ContainsKey(OpenApiOperationTool.IdempotencyArgument))
        {
            arguments[OpenApiOperationTool.IdempotencyArgument] = idempotencyKey;
        }

        try
        {
            var result = await tool.InvokeAsync(arguments, new McpToolContext(api, catalog.McpOptions, time), cancellationToken).ConfigureAwait(false);
            return new AgentApiResult(result.HttpStatus ?? (result.IsError ? 0 : 200), Clean(result.Text));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            return new AgentApiResult(0, "Nie można połączyć się z API aplikacji lub upłynął limit czasu.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or FormatException or InvalidCastException or OverflowException)
        {
            return new AgentApiResult(0, "Niepoprawne argumenty narzędzia: sprawdź typy i format pól wg schematu wejścia.");
        }
    }

    public async Task<AgentApiResult> SendAsync(string method, string path, JsonNode? body, string? idempotencyKey, CancellationToken cancellationToken)
    {
        try
        {
            var response = await api.SendAsync(new HttpMethod(method), path, null, body, idempotencyKey, cancellationToken).ConfigureAwait(false);
            return new AgentApiResult(response.Status, Clean(response.Text));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            return new AgentApiResult(0, "Nie można połączyć się z API aplikacji lub upłynął limit czasu.");
        }
    }

    private static string Clean(string text) => OutputGuard.Truncate(OutputGuard.Redact(text), MaxResultChars);
}
