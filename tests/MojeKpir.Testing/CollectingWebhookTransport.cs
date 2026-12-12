using System.Collections.Concurrent;
using MojeKpir.Infrastructure.Akcje;

namespace MojeKpir.Testing;

/// <summary>Jedno „wysłane” żądanie webhooka.</summary>
public sealed record SentWebhook(Uri Url, string Body, IReadOnlyDictionary<string, string> Headers);

/// <summary>Transport webhooków dla testów: zapisuje żądania i zwraca zaprogramowany kod odpowiedzi (domyślnie 200).</summary>
public sealed class CollectingWebhookTransport : IWebhookTransport
{
    private readonly ConcurrentQueue<SentWebhook> _sent = new();

    public int StatusCode { get; set; } = 200;

    public IReadOnlyCollection<SentWebhook> Sent => [.. _sent];

    public void Reset()
    {
        _sent.Clear();
        StatusCode = 200;
    }

    public Task<int> PostAsync(Uri url, string body, IReadOnlyDictionary<string, string> headers, TimeSpan timeout, CancellationToken cancellationToken)
    {
        _sent.Enqueue(new SentWebhook(url, body, headers));
        return Task.FromResult(StatusCode);
    }
}
