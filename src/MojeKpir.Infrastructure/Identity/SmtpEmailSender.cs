using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Infrastructure.Identity;

public sealed class SmtpOptions
{
    public const string Section = "Email:Smtp";

    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    /// <summary>TLS jest wymagany poza Development; lokalnie Mailpit działa bez TLS.</summary>
    public bool UseTls { get; set; } = true;

    public string? User { get; set; }

    public string? Password { get; set; }

    public string From { get; set; } = "MojeKPiR <no-reply@localhost>";
}

/// <summary>Wysyłka przez SMTP (MailKit). Brak hosta (np. Development bez Mailpit) → wiadomość pomijana z ostrzeżeniem, bez treści.</summary>
internal sealed partial class SmtpEmailSender(IOptions<SmtpOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.Host);

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var smtp = options.Value;
        if (string.IsNullOrWhiteSpace(smtp.Host))
        {
            LogNotConfigured();
            return;
        }

        var mime = new MimeMessage();
        mime.From.Add(MailboxAddress.Parse(smtp.From));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        if (message.ReplyTo is { Length: > 0 } odpowiedz)
        {
            mime.ReplyTo.Add(MailboxAddress.Parse(odpowiedz));
        }

        var body = new BodyBuilder { TextBody = message.TextBody };
        foreach (var zalacznik in message.Attachments)
        {
            body.Attachments.Add(zalacznik.FileName, zalacznik.Content, ContentType.Parse(zalacznik.ContentType));
        }

        mime.Body = body.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(smtp.Host, smtp.Port, smtp.UseTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(smtp.User))
        {
            await client.AuthenticateAsync(smtp.User, smtp.Password ?? string.Empty, cancellationToken).ConfigureAwait(false);
        }

        await client.SendAsync(mime, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(true, cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SMTP nie jest skonfigurowany (Email:Smtp:Host) — wiadomość pominięta.")]
    private partial void LogNotConfigured();
}
