using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Emails;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Passwords;

public sealed record ZapomnialemHasla(string Email) : ICommand;

public sealed class ZapomnialemHaslaValidator : AbstractValidator<ZapomnialemHasla>
{
    public ZapomnialemHaslaValidator() => RuleFor(x => x.Email).ValidEmail();
}

internal sealed class ZapomnialemHaslaHandler(IIdentityGateway gateway, IEventPublisher publisher) : IRequestHandler<ZapomnialemHasla, Result>
{
    public async Task<Result> Handle(ZapomnialemHasla request, CancellationToken cancellationToken)
    {
        var token = await gateway.CreatePasswordResetTokenAsync(request.Email, cancellationToken).ConfigureAwait(false);
        if (token is not null)
        {
            publisher.Publish(new ZazadanoWyslaniaEmaila(request.Email, EmailTemplateNames.PasswordReset, token, null));
        }

        return Result.Success();
    }
}
