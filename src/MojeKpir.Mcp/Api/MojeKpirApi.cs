using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using MojeKpir.Mcp.Configuration;

namespace MojeKpir.Mcp.Api;

/// <summary>Odpowiedź API zredukowana do tego, czego potrzebują narzędzia.</summary>
public sealed record ApiResponse(int Status, string? ContentType, byte[] Body, string? ContentDisposition = null)
{
    public bool IsSuccess => Status is >= 200 and < 300;

    public string Text => Encoding.UTF8.GetString(Body);
}

/// <summary>Jedyna droga serwera MCP do aplikacji: publiczne REST API (<c>/api/v1</c>). Uprawnienia, tenant, RLS i audyt egzekwuje API.</summary>
public interface IMojeKpirApi
{
    Task<ApiResponse> SendAsync(HttpMethod method, string path, IReadOnlyDictionary<string, string>? query, JsonNode? body, string? idempotencyKey, CancellationToken cancellationToken);

    Task<ApiResponse> SendMultipartAsync(string path, IReadOnlyDictionary<string, string> fields, string fileField, string fileName, string contentType, byte[] content, CancellationToken cancellationToken);
}

/// <summary>Dostawca poświadczeń na żądanie (domyślnie z konfiguracji; host HTTP może przekazywać nagłówki klienta MCP).</summary>
public interface IApiCredentialProvider
{
    /// <summary>Zwraca (nazwa nagłówka, wartość) albo <c>null</c>, gdy brak poświadczeń.</summary>
    (string Header, string Value)? GetCredential();
}

internal sealed class ConfigurationCredentialProvider(IOptions<McpOptions> options) : IApiCredentialProvider
{
    public (string Header, string Value)? GetCredential() => Resolve(options.Value.ApiKey, options.Value.AccessToken);

    internal static (string Header, string Value)? Resolve(string? apiKey, string? accessToken)
    {
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            return ("X-Api-Key", apiKey.Trim());
        }

        return string.IsNullOrWhiteSpace(accessToken) ? null : ("Authorization", "Bearer " + accessToken.Trim());
    }
}

/// <summary>Klient HTTP API. Ścieżki podawane względem <c>/api/v1</c>.</summary>
public sealed class MojeKpirApiClient(HttpClient http, IApiCredentialProvider credentials) : IMojeKpirApi
{
    public const string ApiPrefix = "/api/v1";

    public async Task<ApiResponse> SendAsync(HttpMethod method, string path, IReadOnlyDictionary<string, string>? query, JsonNode? body, string? idempotencyKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, BuildUri(path, query));
        Authorize(request);
        if (!string.IsNullOrEmpty(idempotencyKey))
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        return await ExecuteAsync(request, cancellationToken);
    }

    public async Task<ApiResponse> SendMultipartAsync(string path, IReadOnlyDictionary<string, string> fields, string fileField, string fileName, string contentType, byte[] content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BuildUri(path, null));
        Authorize(request);
        using var form = new MultipartFormDataContent();
        foreach (var (key, value) in fields)
        {
            form.Add(new StringContent(value, Encoding.UTF8), key);
        }

        var file = new ByteArrayContent(content);
        file.Headers.ContentType = MediaTypeHeaderValue.TryParse(contentType, out var parsed) ? parsed : new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, fileField, fileName);
        request.Content = form;
        return await ExecuteAsync(request, cancellationToken);
    }

    private static string BuildUri(string path, IReadOnlyDictionary<string, string>? query)
    {
        var uri = ApiPrefix + (path.StartsWith('/') ? path : "/" + path);
        if (query is { Count: > 0 })
        {
            uri += "?" + string.Join('&', query.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
        }

        return uri;
    }

    private void Authorize(HttpRequestMessage request)
    {
        if (credentials.GetCredential() is { } credential)
        {
            request.Headers.TryAddWithoutValidation(credential.Header, credential.Value);
        }
    }

    private async Task<ApiResponse> ExecuteAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return new ApiResponse(
            (int)response.StatusCode,
            response.Content.Headers.ContentType?.ToString(),
            bytes,
            response.Content.Headers.ContentDisposition?.ToString());
    }
}
