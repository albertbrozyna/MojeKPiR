namespace MojeKpir.Application.Identity.Abstractions;

public sealed record EmailMessage(string To, string Subject, string TextBody)
{
    /// <summary>Adres odpowiedzi (np. e-mail firmy wystawiającej fakturę); nadawcą technicznym pozostaje serwer.</summary>
    public string? ReplyTo { get; init; }

    public IReadOnlyList<EmailAttachment> Attachments { get; init; } = [];
}

public sealed record EmailAttachment(string FileName, string ContentType, byte[] Content);

/// <summary>Port wysyłki e-maili (SMTP lokalnie; adaptery chmurowe w etapie 15a).</summary>
public interface IEmailSender
{
    /// <summary>Czy wysyłka jest skonfigurowana. Gdy nie — wiadomości są pomijane, więc wywołujący, który raportuje wynik, musi to sprawdzić.</summary>
    bool IsConfigured => true;

    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
