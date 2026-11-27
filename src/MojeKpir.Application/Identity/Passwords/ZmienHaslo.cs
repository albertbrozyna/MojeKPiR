using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Passwords;

public sealed record ZmienHaslo(string CurrentPassword, string NewPassword) : ICommand;

public sealed class ZmienHasloValidator : AbstractValidator<ZmienHaslo>
{
    public ZmienHasloValidator(IOptions<IdentityOptions> options)
    {
        RuleFor(x => x.CurrentPassword).Required(PolitykaHasla.MaksymalnaDlugosc * 4);
        RuleFor(x => x.NewPassword).ValidNewPassword(options);
    }
}

/// <summary>Zmiana hasła wymaga obecnego hasła i odwołuje pozostałe sesje (bieżąca zostaje).</summary>
internal sealed class ZmienHasloHandler(
    ICurrentUser user,
    IIdentityGateway gateway,
    IBreachedPasswordChecker breaches,
    ISesjaRepository sessions,
    TimeProvider time) : IRequestHandler<ZmienHaslo, Result>
{
    public async Task<Result> Handle(ZmienHaslo request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        if (await breaches.IsBreachedAsync(request.NewPassword, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation(
                "validation.failed",
                "Dane wejściowe są niepoprawne.",
                new Dictionary<string, string[]> { ["NewPassword"] = ["To hasło wystąpiło w znanym wycieku danych — wybierz inne."] });
        }

        var result = await gateway.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return result;
        }

        var now = time.GetUtcNow();
        foreach (var session in await sessions.ListActiveAsync(userId, now, cancellationToken).ConfigureAwait(false))
        {
            if (session.Id != user.SessionId)
            {
                session.Odwolaj(now);
            }
        }

        return Result.Success();
    }
}
