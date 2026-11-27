using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Emails;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Account;

public sealed record ZmienEmail(string NewEmail, string CurrentPassword) : ICommand;

public sealed class ZmienEmailValidator : AbstractValidator<ZmienEmail>
{
    public ZmienEmailValidator()
    {
        RuleFor(x => x.NewEmail).ValidEmail();
        RuleFor(x => x.CurrentPassword).Required(PolitykaHasla.MaksymalnaDlugosc * 4);
    }
}

/// <summary>Potwierdzenie na nowy adres + powiadomienie na stary.</summary>
internal sealed class ZmienEmailHandler(ICurrentUser user, IIdentityGateway gateway, IEventPublisher publisher) : IRequestHandler<ZmienEmail, Result>
{
    public async Task<Result> Handle(ZmienEmail request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var result = await gateway.RequestEmailChangeAsync(userId, request.NewEmail, request.CurrentPassword, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return result.Error;
        }

        publisher.Publish(new ZazadanoWyslaniaEmaila(request.NewEmail, EmailTemplateNames.EmailChangeConfirm, result.Value.Token, null));
        publisher.Publish(new ZazadanoWyslaniaEmaila(result.Value.CurrentEmail, EmailTemplateNames.EmailChangeNotice, null, request.NewEmail));
        return Result.Success();
    }
}

public sealed record PotwierdzZmianeEmaila(string NewEmail, string Token) : ICommand;

public sealed class PotwierdzZmianeEmailaValidator : AbstractValidator<PotwierdzZmianeEmaila>
{
    public PotwierdzZmianeEmailaValidator()
    {
        RuleFor(x => x.NewEmail).ValidEmail();
        RuleFor(x => x.Token).Required();
    }
}

internal sealed class PotwierdzZmianeEmailaHandler(ICurrentUser user, IIdentityGateway gateway) : IRequestHandler<PotwierdzZmianeEmaila, Result>
{
    public Task<Result> Handle(PotwierdzZmianeEmaila request, CancellationToken cancellationToken) =>
        user.UserId is not { } userId
            ? Task.FromResult<Result>(IdentityErrors.NotAuthenticated)
            : gateway.ConfirmEmailChangeAsync(userId, request.NewEmail, request.Token, cancellationToken);
}
