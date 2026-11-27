using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Identity.Abstractions;

public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt);

public interface ITokenIssuer
{
    IssuedAccessToken Issue(UserId userId, SesjaId sessionId, DateTimeOffset now);
}
