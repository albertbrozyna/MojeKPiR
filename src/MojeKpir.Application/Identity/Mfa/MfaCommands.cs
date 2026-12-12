using System.Security.Cryptography;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Mfa;

internal static class MfaSupport
{
    public const string SecretPurpose = "mfa-totp";

    public static readonly Error CodeInvalid = Error.Unauthorized("mfa.kod_niepoprawny", "Nieprawidłowy kod.");

    public static EncryptionContext Context(UserId user) => new(null, SecretPurpose, user.Value.ToString());

    private const string RecoveryAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string[] NewRecoveryCodes(int count = 10) =>
        [.. Enumerable.Range(0, count).Select(_ =>
        {
            var chars = RandomNumberGenerator.GetItems<char>(RecoveryAlphabet, 10);
            return new string(chars[..5]) + "-" + new string(chars[5..]);
        })];

    public static string HashRecovery(string code) =>
        RefreshTokenSecret.Hash("recovery:" + code.Trim().ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal));

    public static Error NotAuthenticated => Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
}

public sealed record MfaSetupDto(string OtpAuthUri, string Secret);

public sealed record RozpocznijKonfiguracjeMfa : ICommand<MfaSetupDto>;

internal sealed class RozpocznijKonfiguracjeMfaHandler(
    ICurrentUser user, IMfaRepository mfa, IIdentityGateway identity, ITotp totp, IFieldEncryptor encryptor, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<RozpocznijKonfiguracjeMfa, Result<MfaSetupDto>>
{
    public async Task<Result<MfaSetupDto>> Handle(RozpocznijKonfiguracjeMfa request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return MfaSupport.NotAuthenticated;
        }

        var account = await identity.GetAccountAsync(userId, cancellationToken).ConfigureAwait(false);
        var secret = totp.GenerateSecret();
        var encrypted = await encryptor.EncryptAsync(secret, MfaSupport.Context(userId), cancellationToken).ConfigureAwait(false);
        var existing = await mfa.GetAsync(userId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            mfa.Add(KonfiguracjaMfa.Rozpocznij(new MfaId(ids.NewId()), userId, encrypted, time.GetUtcNow()));
        }
        else
        {
            var replaced = existing.PodmienSekret(encrypted);
            if (replaced.IsFailure)
            {
                return replaced.Error;
            }
        }

        return new MfaSetupDto(totp.OtpAuthUri(account?.Email ?? userId.Value.ToString(), secret), secret);
    }
}

public sealed record MfaConfirmedDto(IReadOnlyList<string> RecoveryCodes);

/// <summary>Potwierdza konfigurację kodem z aplikacji i zwraca kody odzyskiwania (jedyny raz).</summary>
[CommitOnFailure]
public sealed record PotwierdzMfa(string Code) : ICommand<MfaConfirmedDto>;

public sealed class PotwierdzMfaValidator : AbstractValidator<PotwierdzMfa>
{
    public PotwierdzMfaValidator() => RuleFor(x => x.Code).NotEmpty().MaximumLength(16);
}

internal sealed class PotwierdzMfaHandler(ICurrentUser user, IMfaRepository mfa, ITotp totp, IFieldEncryptor encryptor, TimeProvider time)
    : IRequestHandler<PotwierdzMfa, Result<MfaConfirmedDto>>
{
    public async Task<Result<MfaConfirmedDto>> Handle(PotwierdzMfa request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return MfaSupport.NotAuthenticated;
        }

        var configuration = await mfa.GetAsync(userId, cancellationToken).ConfigureAwait(false);
        if (configuration is null)
        {
            return Error.NotFound("mfa.brak_konfiguracji", "Najpierw rozpocznij konfigurację MFA.").WithKey("mfa.brak_konfiguracji.start");
        }

        var now = time.GetUtcNow();
        var secret = await encryptor.DecryptAsync(configuration.SekretZaszyfrowany, MfaSupport.Context(userId), cancellationToken).ConfigureAwait(false);
        var step = totp.Verify(secret, request.Code, now);
        var codes = MfaSupport.NewRecoveryCodes();
        var result = step is { } s
            ? configuration.Potwierdz(s, codes.Select(MfaSupport.HashRecovery), now)
            : configuration.ZarejestrujBlad(now);
        return result.IsFailure ? result.Error : new MfaConfirmedDto(codes);
    }
}

public sealed record StatusMfaDto(bool Enabled, int RecoveryCodesLeft, bool Required);

public sealed record PobierzStatusMfa : IQuery<StatusMfaDto>;

internal sealed class PobierzStatusMfaHandler(ICurrentUser user, IMfaRepository mfa, IPrivilegedRoleChecker privileged)
    : IRequestHandler<PobierzStatusMfa, Result<StatusMfaDto>>
{
    public async Task<Result<StatusMfaDto>> Handle(PobierzStatusMfa request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return MfaSupport.NotAuthenticated;
        }

        var configuration = await mfa.GetAsync(userId, cancellationToken).ConfigureAwait(false);
        var enabled = configuration is { Potwierdzona: true };
        return new StatusMfaDto(
            enabled, enabled ? configuration!.PozostaleKodyOdzyskiwania : 0, await privileged.HasPrivilegedRoleAnywhereAsync(userId, cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>Wyłączenie MFA — step-up; zabronione dla użytkowników z rolą Owner/Accountant w jakiejkolwiek firmie.</summary>
[RequiresStepUp]
public sealed record WylaczMfa : ICommand;

internal sealed class WylaczMfaHandler(ICurrentUser user, IMfaRepository mfa, IPrivilegedRoleChecker privileged) : IRequestHandler<WylaczMfa, Result>
{
    public async Task<Result> Handle(WylaczMfa request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return MfaSupport.NotAuthenticated;
        }

        if (await privileged.HasPrivilegedRoleAnywhereAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            return Error.BusinessRule("mfa.wymagane_dla_roli", "Użytkownik z rolą właściciela lub księgowego nie może wyłączyć MFA.");
        }

        var configuration = await mfa.GetAsync(userId, cancellationToken).ConfigureAwait(false);
        if (configuration is null)
        {
            return Error.NotFound("mfa.brak_konfiguracji", "MFA nie jest włączone.");
        }

        mfa.Remove(configuration);
        return Result.Success();
    }
}

public sealed record NoweKodyOdzyskiwaniaDto(IReadOnlyList<string> RecoveryCodes);

[RequiresStepUp]
public sealed record WygenerujKodyOdzyskiwania : ICommand<NoweKodyOdzyskiwaniaDto>;

internal sealed class WygenerujKodyOdzyskiwaniaHandler(ICurrentUser user, IMfaRepository mfa) : IRequestHandler<WygenerujKodyOdzyskiwania, Result<NoweKodyOdzyskiwaniaDto>>
{
    public async Task<Result<NoweKodyOdzyskiwaniaDto>> Handle(WygenerujKodyOdzyskiwania request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return MfaSupport.NotAuthenticated;
        }

        var configuration = await mfa.GetAsync(userId, cancellationToken).ConfigureAwait(false);
        if (configuration is not { Potwierdzona: true })
        {
            return Error.NotFound("mfa.brak_konfiguracji", "MFA nie jest włączone.");
        }

        var codes = MfaSupport.NewRecoveryCodes();
        configuration.UstawKodyOdzyskiwania(codes.Select(MfaSupport.HashRecovery));
        return new NoweKodyOdzyskiwaniaDto(codes);
    }
}

/// <summary>Drugi etap logowania: token pośredni + kod TOTP albo kod odzyskiwania → pełne tokeny (<c>amr=pwd,mfa</c>).</summary>
[CommitOnFailure]
public sealed record ZalogujDrugiCzynnik(string MfaToken, string Code) : ICommand<TokenPair>;

public sealed class ZalogujDrugiCzynnikValidator : AbstractValidator<ZalogujDrugiCzynnik>
{
    public ZalogujDrugiCzynnikValidator()
    {
        RuleFor(x => x.MfaToken).NotEmpty().MaximumLength(1024);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
    }
}

internal sealed class ZalogujDrugiCzynnikHandler(
    IMfaChallengeTokens challenges, IMfaRepository mfa, ITotp totp, IFieldEncryptor encryptor, SessionIssuer sessions, TimeProvider time)
    : IRequestHandler<ZalogujDrugiCzynnik, Result<TokenPair>>
{
    public async Task<Result<TokenPair>> Handle(ZalogujDrugiCzynnik request, CancellationToken cancellationToken)
    {
        if (challenges.Validate(request.MfaToken) is not { } userId)
        {
            return MfaSupport.CodeInvalid;
        }

        var configuration = await mfa.GetAsync(userId, cancellationToken).ConfigureAwait(false);
        if (configuration is not { Potwierdzona: true })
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
        return verification.IsFailure ? verification.Error : sessions.Start(userId, KanalSesji.Token, mfa: true);
    }
}
