using System.Collections.Concurrent;
using System.Net;
using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Testing;

/// <summary>Testowy <see cref="IEmailSender"/> zbierający wiadomości; pozwala wyciągnąć token z linku.</summary>
public sealed class CollectingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _messages = new();

    public IReadOnlyCollection<EmailMessage> Messages => [.. _messages];

    /// <summary>Wiadomości, dla których wysyłka ma się nie udać (symulacja awarii serwera poczty).</summary>
    public Func<EmailMessage, bool>? Failure { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (Failure?.Invoke(message) == true)
        {
            throw new IOException("Serwer poczty niedostępny (test).");
        }

        _messages.Enqueue(message);
        return Task.CompletedTask;
    }

    public EmailMessage? Last(string to, string? subjectContains = null) =>
        _messages.Where(m => string.Equals(m.To, to, StringComparison.OrdinalIgnoreCase)
            && (subjectContains is null || m.Subject.Contains(subjectContains, StringComparison.OrdinalIgnoreCase))).LastOrDefault();

    /// <summary>Token z parametru <c>token=</c> w linku ostatniej wiadomości.</summary>
    public string TokenFor(string to, string subjectContains)
    {
        var body = Last(to, subjectContains)?.TextBody ?? throw new InvalidOperationException($"Brak wiadomości '{subjectContains}' do {to}.");
        var marker = "token=";
        var start = body.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = body.IndexOfAny(['&', '\n', ' '], start);
        return WebUtility.UrlDecode(end < 0 ? body[start..] : body[start..end]);
    }

    public void Clear() => _messages.Clear();
}
