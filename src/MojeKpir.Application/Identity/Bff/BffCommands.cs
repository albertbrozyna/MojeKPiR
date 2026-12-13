using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Authentication;
using MojeKpir.Application.Identity.Mfa;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Application.Identity.Bff;

/// <summary>
/// Wynik BFF: <see cref="Handle"/> to surowy uchwyt sesji cookie przeznaczony wyłącznie do nagłówka <c>Set-Cookie</c> — warstwa API
/// nigdy nie umieszcza go w treści odpowiedzi (przeglądarka nie dostaje tokenów).
/// </summary>
public sealed record BffSessionOutcome(string? Handle, string? MfaToken, Guid? TenantId = null) : IAuditSubject
{
    string IAuditSubject.ResourceType => "sesja";

    string IAuditSubject.ResourceId => Handle is null ? "mfa_pending" : "cookie";
}

/// <summary>Logowanie hasłem w kanale cookie (BFF): sesja z uchwytem albo token pośredni MFA.</summary>
[CommitOnFailure]
public sealed record BffZaloguj(string Email, string Password) : ICommand<BffSessionOutcome>;

public sealed class BffZalogujValidator : AbstractValidator<BffZaloguj>
{
    public BffZalogujValidator()
    {
        RuleFor(x => x.Email).Required(IdentityRules.MaxEmailLength);
        RuleFor(x => x.Password).Required(PolitykaHasla.MaksymalnaDlugosc * 4);
    }
}

internal sealed class BffZalogujHandler(IIdentityGateway gateway, SessionIssuer sessions, IMfaRepository mfa, IMfaChallengeTokens challenges)
    : IRequestHandler<BffZaloguj, Result<BffSessionOutcome>>
{
    public async Task<Result<BffSessionOutcome>> Handle(BffZaloguj request, CancellationToken cancellationToken)
    {
        var check = await gateway.CheckCredentialsAsync(request.Email, request.Password, cancellationToken).ConfigureAwait(false);
        switch (check.Status)
        {
            case CredentialStatus.Success when check.UserId is { } userId:
                return await mfa.IsEnabledAsync(userId, cancellationToken).ConfigureAwait(false)
                    ? new BffSessionOutcome(null, challenges.Create(userId, TimeSpan.FromMinutes(5)))
                    : new BffSessionOutcome(sessions.StartCookie(userId), null);
            case CredentialStatus.EmailNotConfirmed:
                return Error.Forbidden("auth.email_not_confirmed", "Potwierdź adres e-mail, aby się zalogować.");
            default:
                return ZalogujHandler.InvalidCredentials;
        }
    }
}

[CommitOnFailure]
public sealed record BffZalogujDrugiCzynnik(string MfaToken, string Code) : ICommand<BffSessionOutcome>;

public sealed class BffZalogujDrugiCzynnikValidator : AbstractValidator<BffZalogujDrugiCzynnik>
{
    public BffZalogujDrugiCzynnikValidator()
    {
        RuleFor(x => x.MfaToken).NotEmpty().MaximumLength(1024);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
    }
}

internal sealed class BffZalogujDrugiCzynnikHandler(
    IMfaChallengeTokens challenges, IMfaRepository mfa, ITotp totp, IFieldEncryptor encryptor, SessionIssuer sessions, TimeProvider time)
    : IRequestHandler<BffZalogujDrugiCzynnik, Result<BffSessionOutcome>>
{
    public async Task<Result<BffSessionOutcome>> Handle(BffZalogujDrugiCzynnik request, CancellationToken cancellationToken)
    {
        if (challenges.Validate(request.MfaToken) is not { } userId
            || await mfa.GetAsync(userId, cancellationToken).ConfigureAwait(false) is not { Potwierdzona: true } configuration)
        {
            return MfaSupport.CodeInvalid;
        }

        var now = time.GetUtcNow();
        var secret = await encryptor.DecryptAsync(configuration.SekretZaszyfrowany, MfaSupport.Context(userId), cancellationToken).ConfigureAwait(false);
        var code = request.Code.Trim();
        var verification = totp.Verify(secret, code, now) is { } step && !configuration.JestZablokowana(now)
            ? configuration.UzyjKodu(step, now)
            : code.Contains('-', StringComparison.Ordinal)
                ? configuration.UzyjKoduOdzyskiwania(MfaSupport.HashRecovery(code), now)
                : configuration.ZarejestrujBlad(now);
        return verification.IsFailure ? verification.Error : new BffSessionOutcome(sessions.StartCookie(userId, mfa: true), null);
    }
}

/// <summary>Step-up w kanale cookie: kod/hasło → nowy uchwyt (rotacja) i odświeżone <c>auth_time</c> sesji.</summary>
[CommitOnFailure]
public sealed record BffStepUp(string? Code, string? Password) : ICommand<BffSessionOutcome>;

public sealed class BffStepUpValidator : AbstractValidator<BffStepUp>
{
    public BffStepUpValidator()
    {
        RuleFor(x => x).Must(x => !string.IsNullOrEmpty(x.Code) || !string.IsNullOrEmpty(x.Password)).WithMessage("Podaj kod albo hasło.");
        RuleFor(x => x.Code).MaximumLength(32);
        RuleFor(x => x.Password).MaximumLength(PolitykaHasla.MaksymalnaDlugosc * 4);
    }
}

internal sealed class BffStepUpHandler(
    ICurrentUser user, IMfaRepository mfa, ITotp totp, IFieldEncryptor encryptor, IIdentityGateway identity, ISesjaRepository sessions,
    SessionIssuer issuer, TimeProvider time) : IRequestHandler<BffStepUp, Result<BffSessionOutcome>>
{
    public async Task<Result<BffSessionOutcome>> Handle(BffStepUp request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId || user.SessionId is not { } sessionId || user.IsApiKey
            || await sessions.GetAsync(sessionId, cancellationToken).ConfigureAwait(false) is not { Kanal: KanalSesji.Cookie } session)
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
        return new BffSessionOutcome(issuer.RotateCookie(session), null, session.AktywnyTenant);
    }
}

/// <summary>Wybór firmy w sesji cookie (tenant zapamiętany po stronie serwera) z rotacją uchwytu.</summary>
public sealed record BffPrzelaczFirme(Guid TenantId) : ICommand<BffSessionOutcome>;

internal sealed class BffPrzelaczFirmeHandler(ICurrentUser user, ITenantRepository tenants, ISesjaRepository sessions, SessionIssuer issuer)
    : IRequestHandler<BffPrzelaczFirme, Result<BffSessionOutcome>>
{
    public async Task<Result<BffSessionOutcome>> Handle(BffPrzelaczFirme request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId || user.SessionId is not { } sessionId || user.IsApiKey
            || await sessions.GetAsync(sessionId, cancellationToken).ConfigureAwait(false) is not { Kanal: KanalSesji.Cookie } session)
        {
            return MfaSupport.NotAuthenticated;
        }

        var firm = (await tenants.ListForUserAsync(userId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(f => f.TenantId == request.TenantId);
        if (firm is not { Czlonkostwo: StatusCzlonkostwa.Aktywne, Status: StatusTenanta.Aktywny })
        {
            return Error.Forbidden("tenant.brak_dostepu", "Brak dostępu do firmy.");
        }

        session.UstawTenant(request.TenantId);
        return new BffSessionOutcome(issuer.RotateCookie(session), null, request.TenantId);
    }
}
