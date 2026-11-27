namespace MojeKpir.Application.Identity.Abstractions;

public sealed record EmailMessage(string To, string Subject, string TextBody);

/// <summary>Port wysyłki e-maili (SMTP lokalnie; adaptery chmurowe w etapie 15a).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
