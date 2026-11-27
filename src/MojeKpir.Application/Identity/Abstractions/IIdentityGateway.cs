using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Abstractions;

public enum RegisterOutcome
{
    Created = 1,
    AlreadyExists = 2,
}

public sealed record RegisterResult(RegisterOutcome Outcome, string? ConfirmationToken);

public enum CredentialStatus
{
    Success = 1,
    InvalidCredentials = 2,
    EmailNotConfirmed = 3,
}

public sealed record CredentialCheck(CredentialStatus Status, UserId? UserId);

public sealed record AccountInfo(UserId UserId, string Email, bool EmailConfirmed, bool IsInstanceAdmin);

public sealed record EmailChangeRequest(string CurrentEmail, string Token);

/// <summary>
/// Port do konta użytkownika (ASP.NET Identity w Infrastructure). Wszystkie operacje na nieistniejącym koncie zużywają
/// podobny czas i zwracają wynik nieodróżnialny od istniejącego (anty-enumeracja, ASVS V2.2).
/// </summary>
public interface IIdentityGateway
{
    Task<RegisterResult> RegisterAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Token potwierdzenia dla niepotwierdzonego konta; null, gdy konto nie istnieje lub jest potwierdzone.</summary>
    Task<string?> CreateEmailConfirmationTokenAsync(string email, CancellationToken cancellationToken);

    Task<Result> ConfirmEmailAsync(string email, string token, CancellationToken cancellationToken);

    Task<CredentialCheck> CheckCredentialsAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Token resetu hasła; null, gdy konta nie ma lub e-mail niepotwierdzony.</summary>
    Task<string?> CreatePasswordResetTokenAsync(string email, CancellationToken cancellationToken);

    /// <summary>Zwraca identyfikator użytkownika, aby wołający mógł odwołać jego sesje.</summary>
    Task<Result<UserId>> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken cancellationToken);

    Task<Result> ChangePasswordAsync(UserId userId, string currentPassword, string newPassword, CancellationToken cancellationToken);

    Task<Result<EmailChangeRequest>> RequestEmailChangeAsync(UserId userId, string newEmail, string currentPassword, CancellationToken cancellationToken);

    Task<Result> ConfirmEmailChangeAsync(UserId userId, string newEmail, string token, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<UserId, string>> GetEmailsAsync(IEnumerable<UserId> userIds, CancellationToken cancellationToken);

    Task<AccountInfo?> GetAccountAsync(UserId userId, CancellationToken cancellationToken);
}
