using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using MojeKpir.Infrastructure.Identity;

namespace MojeKpir.Api.Bff;

public static class SessionCookieDefaults
{
    public const string Scheme = "Session";

    /// <summary>Prefiks <c>__Host-</c> wymusza Secure, Path=/ i brak Domain.</summary>
    public const string CookieName = "__Host-mkp_session";

    public const string CsrfHeader = "X-CSRF";

    public const string CsrfCookieName = "__Host-mkp_csrf";

    public const string ChannelClaim = "channel";
}

/// <summary>Uwierzytelnienie sesją cookie (BFF): uchwyt z ciasteczka → sesja po stronie serwera; claimy jak w access tokenie (<c>sub</c>, <c>sid</c>, <c>tid</c>, <c>amr</c>, <c>auth_time</c>).</summary>
internal sealed class SessionCookieAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, ICookieSessionAuthenticator authenticator)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(SessionCookieDefaults.CookieName, out var handle) || string.IsNullOrEmpty(handle))
        {
            return AuthenticateResult.NoResult();
        }

        var identity = await authenticator.AuthenticateAsync(handle, Context.RequestAborted).ConfigureAwait(false);
        if (identity is null)
        {
            return AuthenticateResult.Fail("Sesja wygasła lub została odwołana.");
        }

        var claims = new List<Claim>
        {
            new("sub", identity.UserId.ToString()),
            new("sid", identity.SessionId.ToString()),
            new("auth_time", identity.AuthTime.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new(SessionCookieDefaults.ChannelClaim, "cookie"),
        };
        claims.AddRange(identity.Amr.Split(',').Select(a => new Claim("amr", a)));
        if (identity.TenantId is { } tenant)
        {
            claims.Add(new Claim("tid", tenant.ToString()));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SessionCookieDefaults.Scheme, "sub", null));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SessionCookieDefaults.Scheme));
    }
}
