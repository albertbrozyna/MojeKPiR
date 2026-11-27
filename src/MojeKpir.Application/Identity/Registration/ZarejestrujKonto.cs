using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Emails;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Registration;

public sealed record ZarejestrujKonto(string Email, string Password) : ICommand;

public sealed class ZarejestrujKontoValidator : AbstractValidator<ZarejestrujKonto>
{
    public ZarejestrujKontoValidator(IOptions<IdentityOptions> options)
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Password).ValidNewPassword(options);
    }
}

/// <summary>Odpowiedź nie zależy od istnienia konta (anty-enumeracja); informację o istniejącym koncie dostaje właściciel e-mailem.</summary>
internal sealed class ZarejestrujKontoHandler(IIdentityGateway gateway, IBreachedPasswordChecker breaches, IEventPublisher publisher)
    : IRequestHandler<ZarejestrujKonto, Result>
{
    public async Task<Result> Handle(ZarejestrujKonto request, CancellationToken cancellationToken)
    {
        if (await breaches.IsBreachedAsync(request.Password, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation(
                "validation.failed",
                "Dane wejściowe są niepoprawne.",
                new Dictionary<string, string[]> { ["Password"] = ["To hasło wystąpiło w znanym wycieku danych — wybierz inne."] });
        }

        var result = await gateway.RegisterAsync(request.Email, request.Password, cancellationToken).ConfigureAwait(false);
        publisher.Publish(result.Outcome == RegisterOutcome.Created
            ? new ZazadanoWyslaniaEmaila(request.Email, EmailTemplateNames.ConfirmEmail, result.ConfirmationToken, null)
            : new ZazadanoWyslaniaEmaila(request.Email, EmailTemplateNames.AccountExists, null, null));
        return Result.Success();
    }
}
