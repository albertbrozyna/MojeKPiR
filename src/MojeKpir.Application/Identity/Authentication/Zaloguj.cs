using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Authentication;

/// <summary>Logowanie hasłem; <see cref="CommitOnFailureAttribute"/> zapisuje licznik nieudanych prób (lockout).</summary>
[CommitOnFailure]
public sealed record Zaloguj(string Email, string Password) : ICommand<TokenPair>;

public sealed class ZalogujValidator : AbstractValidator<Zaloguj>
{
    public ZalogujValidator()
    {
        RuleFor(x => x.Email).Required(IdentityRules.MaxEmailLength);
        RuleFor(x => x.Password).Required(PolitykaHasla.MaksymalnaDlugosc * 4);
    }
}

internal sealed class ZalogujHandler(IIdentityGateway gateway, SessionIssuer sessions) : IRequestHandler<Zaloguj, Result<TokenPair>>
{
    public static readonly Error InvalidCredentials =
        Error.Unauthorized("auth.invalid_credentials", "Nieprawidłowy adres e-mail lub hasło.");

    public async Task<Result<TokenPair>> Handle(Zaloguj request, CancellationToken cancellationToken)
    {
        var check = await gateway.CheckCredentialsAsync(request.Email, request.Password, cancellationToken).ConfigureAwait(false);
        switch (check.Status)
        {
            case CredentialStatus.Success when check.UserId is { } userId:
                return sessions.Start(userId, KanalSesji.Token);
            case CredentialStatus.EmailNotConfirmed:
                return Error.Forbidden("auth.email_not_confirmed", "Potwierdź adres e-mail, aby się zalogować.");
            default:
                return InvalidCredentials;
        }
    }
}
