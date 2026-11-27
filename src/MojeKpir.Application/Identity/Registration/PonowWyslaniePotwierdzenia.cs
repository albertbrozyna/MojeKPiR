using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Emails;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Registration;

public sealed record PonowWyslaniePotwierdzenia(string Email) : ICommand;

public sealed class PonowWyslaniePotwierdzeniaValidator : AbstractValidator<PonowWyslaniePotwierdzenia>
{
    public PonowWyslaniePotwierdzeniaValidator() => RuleFor(x => x.Email).ValidEmail();
}

internal sealed class PonowWyslaniePotwierdzeniaHandler(IIdentityGateway gateway, IEventPublisher publisher)
    : IRequestHandler<PonowWyslaniePotwierdzenia, Result>
{
    public async Task<Result> Handle(PonowWyslaniePotwierdzenia request, CancellationToken cancellationToken)
    {
        var token = await gateway.CreateEmailConfirmationTokenAsync(request.Email, cancellationToken).ConfigureAwait(false);
        if (token is not null)
        {
            publisher.Publish(new ZazadanoWyslaniaEmaila(request.Email, EmailTemplateNames.ConfirmEmail, token, null));
        }

        return Result.Success();
    }
}
