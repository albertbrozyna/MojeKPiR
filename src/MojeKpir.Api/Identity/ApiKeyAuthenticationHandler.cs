using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Security;
using MojeKpir.Infrastructure.Tenancy;

namespace MojeKpir.Api.Identity;

public static class ApiKeyDefaults
{
    public const string Scheme = "ApiKey";
}

/// <summary>
/// Uwierzytelnianie kluczem API (<c>Authorization: ApiKey mkp_…</c> lub <c>X-Api-Key</c>). Principal działa w imieniu twórcy klucza
/// w firmie z klucza (<c>tid</c>), z <c>amr=apikey</c> — bez MFA i bez step-upu; uprawnienia ograniczone do zakresu klucza.
/// </summary>
internal sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, IApiKeyAuthenticator authenticator, IZdarzeniaBezpieczenstwa zdarzenia)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public static string? ExtractKey(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (header.StartsWith("ApiKey ", StringComparison.OrdinalIgnoreCase))
        {
            return header["ApiKey ".Length..].Trim();
        }

        var custom = request.Headers["X-Api-Key"].ToString();
        return string.IsNullOrWhiteSpace(custom) ? null : custom.Trim();
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (ExtractKey(Request) is not { } key)
        {
            return AuthenticateResult.NoResult();
        }

        var identity = await authenticator.AuthenticateAsync(key, Context.RequestAborted).ConfigureAwait(false);
        if (identity is null)
        {
            zdarzenia.Zglos(ZdarzenieBezpieczenstwa.KluczApiOdrzucony, "klucz_nieprawidlowy", Request.Method);
            return AuthenticateResult.Fail("Nieprawidłowy lub wygasły klucz API.");
        }

        var claims = new[]
        {
            new Claim("sub", identity.CreatorId.ToString()),
            new Claim("tid", identity.TenantId.ToString()),
            new Claim("apikey_id", identity.KeyId.ToString()),
            new Claim("amr", "apikey"),
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, ApiKeyDefaults.Scheme, "sub", null));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, ApiKeyDefaults.Scheme));
    }
}
