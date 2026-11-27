using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Identity.Sessions;

/// <summary>Zakłada sesję i wydaje parę tokenów (współdzielone przez logowanie tokenowe i — w 02f — cookie).</summary>
internal sealed class SessionIssuer(
    ISesjaRepository sessions,
    ITokenIssuer tokens,
    IIdGenerator ids,
    TimeProvider time,
    IClientInfo client,
    IOptions<IdentityOptions> options)
{
    public TokenPair Start(UserId userId, KanalSesji channel, bool mfa = false)
    {
        var now = time.GetUtcNow();
        var settings = options.Value;
        var refresh = RefreshTokenSecret.Generate();
        var (session, _) = SesjaUzytkownika.Utworz(
            new SesjaId(ids.NewId()), userId, channel, client.UserAgent, client.IpAddress, now,
            settings.SessionLifetime, new RefreshTokenId(ids.NewId()), RefreshTokenSecret.Hash(refresh), settings.RefreshTokenLifetime,
            mfa ? "pwd,mfa" : "pwd");
        sessions.Add(session);
        return Pair(userId, session.Id, refresh, now, null, session.Amr, session.AuthTime);
    }

    /// <summary>Zakłada sesję cookie (BFF) i zwraca surowy uchwyt do ustawienia w ciasteczku (nigdy w treści odpowiedzi).</summary>
    public string StartCookie(UserId userId, bool mfa = false)
    {
        var now = time.GetUtcNow();
        var handle = RefreshTokenSecret.Generate();
        sessions.Add(SesjaUzytkownika.UtworzCookie(
            new SesjaId(ids.NewId()), userId, client.UserAgent, client.IpAddress, now, options.Value.SessionLifetime,
            RefreshTokenSecret.Hash(handle), mfa ? "pwd,mfa" : "pwd"));
        return handle;
    }

    /// <summary>Rotuje uchwyt istniejącej sesji cookie i zwraca nowy surowy uchwyt.</summary>
    public string RotateCookie(SesjaUzytkownika session)
    {
        var handle = RefreshTokenSecret.Generate();
        session.RotujUchwyt(RefreshTokenSecret.Hash(handle), time.GetUtcNow());
        return handle;
    }

    public TokenPair Pair(
        UserId userId, SesjaId sessionId, string refreshToken, DateTimeOffset now, MojeKpir.Domain.SharedKernel.Primitives.TenantId? tenantId, string amr, DateTimeOffset authTime)
    {
        var access = tokens.Issue(userId, sessionId, now, tenantId, new TokenAuthContext(amr.Split(','), authTime));
        return new TokenPair(access.Token, access.ExpiresAt, refreshToken, sessionId.Value);
    }
}
