using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Passwords;

public sealed record ResetujHaslo(string Email, string Token, string NewPassword) : ICommand;

public sealed class ResetujHasloValidator : AbstractValidator<ResetujHaslo>
{
    public ResetujHasloValidator(IOptions<IdentityOptions> options)
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Token).Required();
        RuleFor(x => x.NewPassword).ValidNewPassword(options);
    }
}

/// <summary>Reset hasła odwołuje wszystkie sesje użytkownika.</summary>
internal sealed class ResetujHasloHandler(
    IIdentityGateway gateway,
    IBreachedPasswordChecker breaches,
    ISesjaRepository sessions,
    TimeProvider time) : IRequestHandler<ResetujHaslo, Result>
{
    public async Task<Result> Handle(ResetujHaslo request, CancellationToken cancellationToken)
    {
        if (await breaches.IsBreachedAsync(request.NewPassword, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation(
                "validation.failed",
                "Dane wejściowe są niepoprawne.",
                new Dictionary<string, string[]> { ["NewPassword"] = ["To hasło wystąpiło w znanym wycieku danych — wybierz inne."] });
        }

        var result = await gateway.ResetPasswordAsync(request.Email, request.Token, request.NewPassword, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return result.Error;
        }

        var now = time.GetUtcNow();
        foreach (var session in await sessions.ListActiveAsync(result.Value, now, cancellationToken).ConfigureAwait(false))
        {
            session.Odwolaj(now);
        }

        return Result.Success();
    }
}
