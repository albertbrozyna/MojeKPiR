using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Identity.Mfa;

/// <summary>TOTP (RFC 6238): generowanie sekretu, URI <c>otpauth://</c> i weryfikacja kodu z oknem ±1 krok.</summary>
public interface ITotp
{
    string GenerateSecret();

    string OtpAuthUri(string accountLabel, string secret);

    /// <summary>Zwraca numer kroku czasowego pasującego do kodu (do ochrony przed ponownym użyciem) lub <c>null</c>.</summary>
    long? Verify(string secret, string code, DateTimeOffset now);
}

public interface IMfaRepository
{
    void Add(KonfiguracjaMfa configuration);

    void Remove(KonfiguracjaMfa configuration);

    Task<KonfiguracjaMfa?> GetAsync(UserId userId, CancellationToken cancellationToken);

    Task<bool> IsEnabledAsync(UserId userId, CancellationToken cancellationToken);
}

/// <summary>Krótkotrwały token pośredni (<c>mfa_pending</c>) wydawany po poprawnym haśle, przed podaniem drugiego składnika.</summary>
public interface IMfaChallengeTokens
{
    string Create(UserId userId, TimeSpan lifetime);

    UserId? Validate(string token);
}

/// <summary>Czy użytkownik ma rolę uprzywilejowaną (Owner/Accountant) w którejkolwiek firmie — wtedy MFA jest obowiązkowe.</summary>
public interface IPrivilegedRoleChecker
{
    Task<bool> HasPrivilegedRoleAnywhereAsync(UserId userId, CancellationToken cancellationToken);
}
