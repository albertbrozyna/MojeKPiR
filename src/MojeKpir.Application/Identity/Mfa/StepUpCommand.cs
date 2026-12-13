using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Mfa;

/// <summary>
/// Ponowne potwierdzenie tożsamości: kodem TOTP/odzyskiwania (gdy MFA włączone) albo hasłem. Odświeża <c>auth_time</c> sesji
/// i wydaje nowy access token (z zachowaniem firmy z bieżącego tokenu).
/// </summary>
[CommitOnFailure]
public sealed record StepUp(string? Code, string? Password) : ICommand<Tenancy.AccessTokenDto>;

public sealed class StepUpValidator : AbstractValidator<StepUp>
{
    public StepUpValidator()
    {
        RuleFor(x => x).Must(x => !string.IsNullOrEmpty(x.Code) || !string.IsNullOrEmpty(x.Password)).WithMessage("Podaj kod albo hasło.");
        RuleFor(x => x.Code).MaximumLength(32);
        RuleFor(x => x.Password).MaximumLength(PolitykaHasla.MaksymalnaDlugosc * 4);
    }
}

internal sealed class StepUpHandler(
    ICurrentUser user,
    IMfaRepository mfa,
    ITotp totp,
    Security.IFieldEncryptor encryptor,
    IIdentityGateway identity,
    ISesjaRepository sessions,
    ITokenIssuer tokens,
    TimeProvider time) : IRequestHandler<StepUp, Result<Tenancy.AccessTokenDto>>
{
    public async Task<Result<Tenancy.AccessTokenDto>> Handle(StepUp request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId || user.SessionId is not { } sessionId || user.IsApiKey)
        {
            return MfaSupport.NotAuthenticated;
        }

        var session = await sessions.GetAsync(sessionId, cancellationToken).ConfigureAwait(false);
        if (session is null)
        {
            return MfaSupport.NotAuthenticated;
        }

        var now = time.GetUtcNow();
        var configuration = await mfa.GetAsync(userId, cancellationToken).ConfigureAwait(false);
        Result verification;
        if (configuration is { Potwierdzona: true })
        {
            if (string.IsNullOrEmpty(request.Code))
            {
                return MfaSupport.CodeInvalid;
            }

            var secret = await encryptor.DecryptAsync(configuration.SekretZaszyfrowany, MfaSupport.Context(userId), cancellationToken).ConfigureAwait(false);
            var code = request.Code.Trim();
            verification = totp.Verify(secret, code, now) is { } step && !configuration.JestZablokowana(now)
                ? configuration.UzyjKodu(step, now)
                : code.Contains('-', StringComparison.Ordinal)
                    ? configuration.UzyjKoduOdzyskiwania(MfaSupport.HashRecovery(code), now)
                    : configuration.ZarejestrujBlad(now);
        }
        else
        {
            var account = await identity.GetAccountAsync(userId, cancellationToken).ConfigureAwait(false);
            var check = account is null || string.IsNullOrEmpty(request.Password)
                ? null
                : await identity.CheckCredentialsAsync(account.Email, request.Password, cancellationToken).ConfigureAwait(false);
            verification = check?.Status == CredentialStatus.Success ? Result.Success() : Error.Unauthorized("auth.invalid_credentials", "Nieprawidłowe dane.").WithKey("auth.invalid_credentials.krok");
        }

        if (verification.IsFailure)
        {
            return verification.Error;
        }

        session.PodniesPoziom(session.Amr, now);
        var issued = tokens.Issue(userId, sessionId, now, user.TenantId, new TokenAuthContext(session.Amr.Split(','), now));
        return new Tenancy.AccessTokenDto(issued.Token, issued.ExpiresAt, user.TenantId?.Value ?? Guid.Empty);
    }
}
