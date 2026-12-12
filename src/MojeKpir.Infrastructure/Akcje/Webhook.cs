using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Akcje;
using MojeKpir.Application.Webhooki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Infrastructure.Akcje;

/// <summary>Transport HTTP webhooków; podmienialny w testach. Implementacja domyślna chroni przed SSRF (<see cref="SafeWebhookTransport"/>).</summary>
public interface IWebhookTransport
{
    /// <summary>Wysyła żądanie POST; zwraca kod odpowiedzi. Błędy sieci/TLS/SSRF to wyjątki.</summary>
    Task<int> PostAsync(Uri url, string body, IReadOnlyDictionary<string, string> headers, TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>Jak <see cref="PostAsync"/>, ale zwraca także początek odpowiedzi (do dziennika webhooków wychodzących); domyślnie bez treści.</summary>
    async Task<WebhookTransportResponse> SendAsync(Uri url, string body, IReadOnlyDictionary<string, string> headers, TimeSpan timeout, CancellationToken cancellationToken) =>
        new(await PostAsync(url, body, headers, timeout, cancellationToken).ConfigureAwait(false), null);
}

/// <summary>Kod odpowiedzi i skrócona treść (do <see cref="WebhookTransportResponse.MaxExcerpt"/> bajtów) — nigdy nagłówki.</summary>
public sealed record WebhookTransportResponse(int StatusCode, string? Excerpt)
{
    public const int MaxExcerpt = 1000;
}

/// <summary>Odrzucenie połączenia z adresem nie-publicznym (ochrona przed SSRF / DNS rebinding).</summary>
public sealed class WebhookBlockedException(string message) : Exception(message);

/// <summary>
/// Rozwiązuje nazwę raz, wymaga aby WSZYSTKIE adresy były publiczne i łączy się z konkretnym zwalidowanym IP (brak drugiego rozwiązania DNS
/// między sprawdzeniem a połączeniem), więc rebinding nie działa. Bez przekierowań, bez proxy, z limitem czasu.
/// </summary>
public sealed class SafeWebhookTransport : IWebhookTransport, IDisposable
{
    private readonly HttpClient _client;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolver;

    public SafeWebhookTransport()
        : this((host, ct) => Dns.GetHostAddressesAsync(host, ct))
    {
    }

    public SafeWebhookTransport(Func<string, CancellationToken, Task<IPAddress[]>> resolver)
    {
        _resolver = resolver;
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = TimeSpan.FromSeconds(5),
            ConnectCallback = ConnectAsync,
        };
        _client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 64 * 1024 };
    }

    /// <summary>Wybiera adres do połączenia; wyjątek, gdy któryś z rozwiązanych adresów nie jest publiczny albo brak adresów.</summary>
    public static IPAddress SelectPublicAddress(IReadOnlyCollection<IPAddress> resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        if (resolved.Count == 0)
        {
            throw new WebhookBlockedException("Nie rozwiązano adresu hosta.");
        }

        if (resolved.Any(a => !PublicIpClassifier.IsPublic(a)))
        {
            throw new WebhookBlockedException("Host wskazuje na adres niepubliczny.");
        }

        return resolved.First();
    }

    public async Task<int> PostAsync(Uri url, string body, IReadOnlyDictionary<string, string> headers, TimeSpan timeout, CancellationToken cancellationToken) =>
        (await SendAsync(url, body, headers, timeout, cancellationToken).ConfigureAwait(false)).StatusCode;

    public async Task<WebhookTransportResponse> SendAsync(Uri url, string body, IReadOnlyDictionary<string, string> headers, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
        return new WebhookTransportResponse((int)response.StatusCode, await ReadExcerptAsync(response, cts.Token).ConfigureAwait(false));
    }

    private static async Task<string?> ReadExcerptAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var buffer = new byte[WebhookTransportResponse.MaxExcerpt];
            var read = 0;
            while (read < buffer.Length)
            {
                var n = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken).ConfigureAwait(false);
                if (n == 0)
                {
                    break;
                }

                read += n;
            }

            return read == 0 ? null : Encoding.UTF8.GetString(buffer, 0, read);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            return null; // treść odpowiedzi jest tylko informacyjna; status już mamy
        }
    }

    public void Dispose() => _client.Dispose();

    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var adresy = IPAddress.TryParse(host, out var literal) ? [literal] : await _resolver(host, cancellationToken).ConfigureAwait(false);
        var ip = SelectPublicAddress(adresy);
        var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(ip, context.DnsEndPoint.Port), cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}

/// <summary>
/// Typ akcji własnej <c>webhook</c>: POST JSON na zwalidowany adres HTTPS z podpisem HMAC-SHA256 (<c>X-MojeKpir-Signature: v1=hex</c> z
/// <c>HMAC(sekret, "{timestamp}.{body}")</c>), identyfikatorem dostarczenia i znacznikiem czasu (ochrona przed powtórzeniem po stronie odbiorcy).
/// Odpowiedź 2xx = sukces; 408/429/5xx i błędy sieci = ponowienie; pozostałe 4xx = błąd trwały; 3xx nie są podążane.
/// </summary>
internal sealed class WebhookActionHandler(IWebhookTransport transport, IOptions<WebhookOptions> options, TimeProvider time) : ICustomActionHandler
{
    public const string TypeCode = "webhook";

    public string Type => TypeCode;

    public string DisplayName => "Webhook HTTPS";

    public bool UsesSecret => true;

    public Result ValidateConfiguration(IReadOnlyDictionary<string, string> configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.Keys.Any(k => k != "url"))
        {
            return Error.Validation("akcje.webhook_konfiguracja", "Konfiguracja webhooka zawiera wyłącznie pole „url”.");
        }

        configuration.TryGetValue("url", out var url);
        var wynik = WebhookUrlPolicy.Waliduj(url, options.Value.DozwoloneHosty);
        return wynik.IsFailure ? wynik.Error : Result.Success();
    }

    public async Task ExecuteAsync(CustomActionInvocation invocation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        invocation.Configuration.TryGetValue("url", out var url);
        var uri = WebhookUrlPolicy.Waliduj(url, options.Value.DozwoloneHosty);
        if (uri.IsFailure)
        {
            throw new PermanentActionFailureException(uri.Error.Code);
        }

        if (invocation.Secret is null)
        {
            throw new PermanentActionFailureException("akcje.webhook_brak_sekretu");
        }

        var body = JsonSerializer.Serialize(new
        {
            deliveryId = invocation.InvocationId,
            tenantId = invocation.TenantId,
            action = invocation.ActionCode,
            resourceType = invocation.ResourceType,
            resourceId = invocation.ResourceId,
            userId = invocation.UserId,
            occurredAt = invocation.At,
        });
        var timestamp = time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var headers = new Dictionary<string, string>
        {
            ["X-MojeKpir-Delivery"] = invocation.InvocationId.ToString(),
            ["X-MojeKpir-Timestamp"] = timestamp,
            ["X-MojeKpir-Signature"] = "v1=" + Sign(invocation.Secret, timestamp, body),
        };

        int status;
        try
        {
            status = await transport.PostAsync(uri.Value, body, headers, TimeSpan.FromSeconds(Math.Clamp(options.Value.TimeoutSekundy, 1, 60)), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is WebhookBlockedException || ex.InnerException is WebhookBlockedException)
        {
            throw new PermanentActionFailureException("akcje.webhook_adres_niepubliczny");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("Webhook nie odpowiedział w limicie czasu.");
        }

        if (status is >= 200 and < 300)
        {
            return;
        }

        if (status is 408 or 429 or >= 500)
        {
            throw new HttpRequestException($"Webhook zwrócił {status}.");
        }

        throw new PermanentActionFailureException($"akcje.webhook_http_{status}");
    }

    public static string Sign(string secret, string timestamp, string body) => WebhookSignature.Sign(secret, timestamp, body);
}
