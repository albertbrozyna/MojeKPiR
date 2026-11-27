using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Identity.Abstractions;

public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>Metody uwierzytelnienia (<c>amr</c>) i chwila silnego uwierzytelnienia (<c>auth_time</c>) przenoszone do access tokenu.</summary>
public sealed record TokenAuthContext(IReadOnlyList<string> Amr, DateTimeOffset AuthTime);

public interface ITokenIssuer
{
    IssuedAccessToken Issue(UserId userId, SesjaId sessionId, DateTimeOffset now, TenantId? tenantId = null, TokenAuthContext? auth = null);
}
