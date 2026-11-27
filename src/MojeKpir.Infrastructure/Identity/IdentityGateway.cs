using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Infrastructure.Identity;

/// <summary>Adapter <see cref="IIdentityGateway"/> na ASP.NET Core Identity (<see cref="UserManager{TUser}"/>).</summary>
internal sealed class IdentityGateway(
    UserManager<AppUser> users,
    IPasswordHasher<AppUser> hasher,
    IIdGenerator ids,
    IOptions<IdentityInfrastructureOptions> options) : IIdentityGateway
{
    private static readonly Error InvalidToken = Error.Validation("auth.invalid_token", "Nieprawidłowy lub wygasły token.");

    public async Task<RegisterResult> RegisterAsync(string email, string password, CancellationToken cancellationToken)
    {
        var existing = await users.FindByEmailAsync(email).ConfigureAwait(false);
        if (existing is not null)
        {
            BurnHash(password);
            return new RegisterResult(RegisterOutcome.AlreadyExists, null);
        }

        var user = new AppUser { Id = ids.NewId(), UserName = email, Email = email };
        var created = await users.CreateAsync(user, password).ConfigureAwait(false);
        if (!created.Succeeded)
        {
            if (created.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
            {
                return new RegisterResult(RegisterOutcome.AlreadyExists, null);
            }

            throw new InvalidOperationException("Utworzenie konta nie powiodło się: " + string.Join(", ", created.Errors.Select(e => e.Code)));
        }

        var token = await users.GenerateEmailConfirmationTokenAsync(user).ConfigureAwait(false);
        return new RegisterResult(RegisterOutcome.Created, token);
    }

    public async Task<string?> CreateEmailConfirmationTokenAsync(string email, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email).ConfigureAwait(false);
        return user is null || user.EmailConfirmed ? null : await users.GenerateEmailConfirmationTokenAsync(user).ConfigureAwait(false);
    }

    public async Task<Result> ConfirmEmailAsync(string email, string token, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email).ConfigureAwait(false);
        if (user is null)
        {
            return InvalidToken;
        }

        var result = await users.ConfirmEmailAsync(user, token).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            return InvalidToken;
        }

        var bootstrap = options.Value.BootstrapAdminEmail;
        if (!string.IsNullOrWhiteSpace(bootstrap) && string.Equals(bootstrap, user.Email, StringComparison.OrdinalIgnoreCase) && !user.IsInstanceAdmin)
        {
            user.IsInstanceAdmin = true;
            await users.UpdateAsync(user).ConfigureAwait(false);
        }

        // Token potwierdzenia jest jednorazowy: zmiana stempla bezpieczeństwa unieważnia kolejne użycia.
        await users.UpdateSecurityStampAsync(user).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<CredentialCheck> CheckCredentialsAsync(string email, string password, CancellationToken cancellationToken)
    {
        var invalid = new CredentialCheck(CredentialStatus.InvalidCredentials, null);
        var user = await users.FindByEmailAsync(email).ConfigureAwait(false);
        if (user is null)
        {
            BurnHash(password);
            return invalid;
        }

        if (await users.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            // Zablokowane konto nie weryfikuje hasła i nie różni się odpowiedzią od złego hasła.
            BurnHash(password);
            return invalid;
        }

        if (!await users.CheckPasswordAsync(user, password).ConfigureAwait(false))
        {
            await users.AccessFailedAsync(user).ConfigureAwait(false);
            return invalid;
        }

        await users.ResetAccessFailedCountAsync(user).ConfigureAwait(false);
        return user.EmailConfirmed
            ? new CredentialCheck(CredentialStatus.Success, new UserId(user.Id))
            : new CredentialCheck(CredentialStatus.EmailNotConfirmed, null);
    }

    public async Task<string?> CreatePasswordResetTokenAsync(string email, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email).ConfigureAwait(false);
        return user is { EmailConfirmed: true } ? await users.GeneratePasswordResetTokenAsync(user).ConfigureAwait(false) : null;
    }

    public async Task<Result<UserId>> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email).ConfigureAwait(false);
        if (user is null)
        {
            BurnHash(newPassword);
            return InvalidToken;
        }

        var result = await users.ResetPasswordAsync(user, token, newPassword).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            return InvalidToken;
        }

        await users.SetLockoutEndDateAsync(user, null).ConfigureAwait(false);
        await users.ResetAccessFailedCountAsync(user).ConfigureAwait(false);
        return new UserId(user.Id);
    }

    public async Task<Result> ChangePasswordAsync(UserId userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.Value.ToString()).ConfigureAwait(false);
        if (user is null)
        {
            return Error.NotFound("konto.nie_znaleziono", "Nie znaleziono konta.");
        }

        var result = await users.ChangePasswordAsync(user, currentPassword, newPassword).ConfigureAwait(false);
        return result.Succeeded
            ? Result.Success()
            : Error.Validation(
                "validation.failed",
                "Dane wejściowe są niepoprawne.",
                new Dictionary<string, string[]> { ["CurrentPassword"] = ["Obecne hasło jest niepoprawne."] });
    }

    public async Task<Result<EmailChangeRequest>> RequestEmailChangeAsync(UserId userId, string newEmail, string currentPassword, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.Value.ToString()).ConfigureAwait(false);
        if (user is null)
        {
            return Error.NotFound("konto.nie_znaleziono", "Nie znaleziono konta.");
        }

        if (!await users.CheckPasswordAsync(user, currentPassword).ConfigureAwait(false))
        {
            return Error.Validation(
                "validation.failed",
                "Dane wejściowe są niepoprawne.",
                new Dictionary<string, string[]> { ["CurrentPassword"] = ["Obecne hasło jest niepoprawne."] });
        }

        var token = await users.GenerateChangeEmailTokenAsync(user, newEmail).ConfigureAwait(false);
        return new EmailChangeRequest(user.Email!, token);
    }

    public async Task<Result> ConfirmEmailChangeAsync(UserId userId, string newEmail, string token, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.Value.ToString()).ConfigureAwait(false);
        if (user is null)
        {
            return InvalidToken;
        }

        var result = await users.ChangeEmailAsync(user, newEmail, token).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            return InvalidToken;
        }

        var renamed = await users.SetUserNameAsync(user, newEmail).ConfigureAwait(false);
        return renamed.Succeeded ? Result.Success() : InvalidToken;
    }

    public async Task<IReadOnlyDictionary<UserId, string>> GetEmailsAsync(IEnumerable<UserId> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Select(u => u.Value).Distinct().ToList();
        return await users.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => new UserId(u.Id), u => u.Email!, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountInfo?> GetAccountAsync(UserId userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.Value.ToString()).ConfigureAwait(false);
        return user is null ? null : new AccountInfo(new UserId(user.Id), user.Email!, user.EmailConfirmed, user.IsInstanceAdmin);
    }

    /// <summary>Wyrównanie czasu odpowiedzi dla nieistniejącego konta (hash „atrapy”).</summary>
    private void BurnHash(string password) => hasher.HashPassword(new AppUser(), password);
}
