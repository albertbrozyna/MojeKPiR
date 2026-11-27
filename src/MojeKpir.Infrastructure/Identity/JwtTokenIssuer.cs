using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Infrastructure.Identity;

/// <summary>Access token JWT (ES256, nagłówek <c>kid</c>). Uprawnienia nie trafiają do tokenu — są sprawdzane per żądanie (ADR-013).</summary>
internal sealed class JwtTokenIssuer(JwtKeyProvider keys, IOptions<JwtOptions> jwt, IOptions<MojeKpir.Application.Identity.Abstractions.IdentityOptions> identity)
    : ITokenIssuer
{
    public const string SessionClaim = "sid";
    public const string TenantClaim = "tid";

    public IssuedAccessToken Issue(UserId userId, SesjaId sessionId, DateTimeOffset now, TenantId? tenantId = null, TokenAuthContext? auth = null)
    {
        var expires = now + identity.Value.AccessTokenLifetime;
        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = userId.Value.ToString(),
            [SessionClaim] = sessionId.Value.ToString(),
            [JwtRegisteredClaimNames.Jti] = Guid.CreateVersion7().ToString(),
            ["amr"] = auth?.Amr.ToArray() ?? ["pwd"],
            ["auth_time"] = (auth?.AuthTime ?? now).ToUnixTimeSeconds(),
        };
        if (tenantId is { } tenant)
        {
            claims[TenantClaim] = tenant.Value.ToString();
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = jwt.Value.Issuer,
            Audience = jwt.Value.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = keys.SigningCredentials,
            Claims = claims,
        };

        return new IssuedAccessToken(new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }
}
