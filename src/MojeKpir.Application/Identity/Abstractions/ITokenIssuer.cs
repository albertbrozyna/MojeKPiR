using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Identity.Abstractions;

public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt);

public interface ITokenIssuer
{
    IssuedAccessToken Issue(UserId userId, SesjaId sessionId, DateTimeOffset now, TenantId? tenantId = null);
}
