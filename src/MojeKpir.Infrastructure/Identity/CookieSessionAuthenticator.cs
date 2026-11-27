using Microsoft.Extensions.Options;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Domain.Identity;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Identity;

public sealed record CookieSessionIdentity(Guid UserId, Guid SessionId, Guid? TenantId, string Amr, DateTimeOffset AuthTime);

public interface ICookieSessionAuthenticator
{
    Task<CookieSessionIdentity?> AuthenticateAsync(string handle, CancellationToken cancellationToken);
}

/// <summary>
/// Uwierzytelnienie uchwytem cookie (BFF): sesja nieodwołana, w limicie absolutnym i bezczynności; hash uchwytu w bazie.
/// Aktywność odnotowywana co najwyżej raz na minutę.
/// </summary>
internal sealed class CookieSessionAuthenticator(
    ISesjaRepository sessions, AppDbContext db, TimeProvider time, IOptions<IdentityOptions> options) : ICookieSessionAuthenticator
{
    private static readonly TimeSpan TouchEvery = TimeSpan.FromMinutes(1);

    public async Task<CookieSessionIdentity?> AuthenticateAsync(string handle, CancellationToken cancellationToken)
    {
        var session = await sessions.GetByCookieHashAsync(RefreshTokenSecret.Hash(handle), cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        if (session is null || session.Kanal != KanalSesji.Cookie || !session.JestAktywna(now) || now - session.OstatnioUzyto > options.Value.CookieIdleTimeout)
        {
            return null;
        }

        if (now - session.OstatnioUzyto > TouchEvery)
        {
            session.Dotknij(now);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new CookieSessionIdentity(session.UserId.Value, session.Id.Value, session.AktywnyTenant, session.Amr, session.AuthTime);
    }
}
