using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Mfa;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Authentication;

/// <summary>Logowanie hasłem; <see cref="CommitOnFailureAttribute"/> zapisuje licznik nieudanych prób (lockout).</summary>
[CommitOnFailure]
public sealed record Zaloguj(string Email, string Password) : ICommand<LoginOutcome>;

/// <summary>Wynik logowania hasłem: tokeny albo (gdy włączone MFA) token pośredni do drugiego etapu.</summary>
public sealed record LoginOutcome(TokenPair? Tokens, string? MfaToken) : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "sesja";

    string Security.IAuditSubject.ResourceId => Tokens?.SessionId.ToString() ?? "mfa_pending";
}

public sealed class ZalogujValidator : AbstractValidator<Zaloguj>
{
    public ZalogujValidator()
    {
        RuleFor(x => x.Email).Required(IdentityRules.MaxEmailLength);
        RuleFor(x => x.Password).Required(PolitykaHasla.MaksymalnaDlugosc * 4);
    }
}

internal sealed class ZalogujHandler(IIdentityGateway gateway, SessionIssuer sessions, IMfaRepository mfa, IMfaChallengeTokens challenges)
    : IRequestHandler<Zaloguj, Result<LoginOutcome>>
{
    public static readonly Error InvalidCredentials =
        Error.Unauthorized("auth.invalid_credentials", "Nieprawidłowy adres e-mail lub hasło.");

    public async Task<Result<LoginOutcome>> Handle(Zaloguj request, CancellationToken cancellationToken)
    {
        var check = await gateway.CheckCredentialsAsync(request.Email, request.Password, cancellationToken).ConfigureAwait(false);
        switch (check.Status)
        {
            case CredentialStatus.Success when check.UserId is { } userId:
                return await mfa.IsEnabledAsync(userId, cancellationToken).ConfigureAwait(false)
                    ? new LoginOutcome(null, challenges.Create(userId, TimeSpan.FromMinutes(5)))
                    : new LoginOutcome(sessions.Start(userId, KanalSesji.Token), null);
            case CredentialStatus.EmailNotConfirmed:
                return Error.Forbidden("auth.email_not_confirmed", "Potwierdź adres e-mail, aby się zalogować.");
            default:
                return InvalidCredentials;
        }
    }
}
