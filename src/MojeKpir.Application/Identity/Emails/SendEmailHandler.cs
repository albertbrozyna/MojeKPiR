using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Identity.Emails;

/// <summary>Konsument outboxa: renderuje szablon i wysyła wiadomość. Błąd wysyłki → ponowienie przez outbox.</summary>
internal sealed class SendEmailHandler(EmailTemplateRegistry templates, IEmailSender sender, IOptions<IdentityOptions> options, ITranslator translator)
    : IEventHandler<ZazadanoWyslaniaEmaila>
{
    public async Task Handle(ZazadanoWyslaniaEmaila domainEvent, CancellationToken cancellationToken)
    {
        var message = templates.Get(domainEvent.Szablon).Render(
            domainEvent.Adres, domainEvent.Token, domainEvent.Dane, options.Value.PublicBaseUrl,
            translator.ForLanguage(domainEvent.Jezyk ?? string.Empty));
        await sender.SendAsync(message, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Alarm bezpieczeństwa do właściciela konta po wykryciu ponownego użycia refresh tokenu.</summary>
internal sealed class RefreshReuseAlertHandler(IIdentityGateway gateway, IEventPublisher publisher)
    : IEventHandler<WykrytoPonowneUzycieTokenu>
{
    public async Task Handle(WykrytoPonowneUzycieTokenu domainEvent, CancellationToken cancellationToken)
    {
        var account = await gateway.GetAccountAsync(new UserId(domainEvent.UserId), cancellationToken).ConfigureAwait(false);
        if (account is not null)
        {
            publisher.Publish(new ZazadanoWyslaniaEmaila(account.Email, EmailTemplateNames.RefreshReuseAlert, null, null));
        }
    }
}
