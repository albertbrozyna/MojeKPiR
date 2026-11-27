using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Identity;

internal sealed class SesjaRepository(AppDbContext db, TimeProvider time) : ISesjaRepository
{
    public void Add(SesjaUzytkownika session) => db.Set<SesjaUzytkownika>().Add(session);

    public async Task<SesjaUzytkownika?> GetAsync(SesjaId id, CancellationToken cancellationToken) =>
        await db.Set<SesjaUzytkownika>().FirstOrDefaultAsync(s => s.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<SesjaUzytkownika?> GetByCookieHashAsync(string handleHash, CancellationToken cancellationToken) =>
        await db.Set<SesjaUzytkownika>().FirstOrDefaultAsync(s => s.UchwytHash == handleHash, cancellationToken).ConfigureAwait(false);

    public async Task<SesjaUzytkownika?> GetByRefreshTokenHashAsync(string hash, CancellationToken cancellationToken)
    {
        var session = await db.Set<SesjaUzytkownika>()
            .FirstOrDefaultAsync(s => s.Tokeny.Any(t => t.Hash == hash), cancellationToken).ConfigureAwait(false);
        if (session is null)
        {
            return null;
        }

        // Tylko niewygasłe tokeny: sesje żyją miesiącami, a wygasłe tokeny nie mają już znaczenia dla rotacji.
        var now = time.GetUtcNow();
        await db.Entry(session).Collection(s => s.Tokeny).Query().Where(t => t.WygasaO > now).LoadAsync(cancellationToken).ConfigureAwait(false);
        return session;
    }

    public async Task<IReadOnlyList<SesjaUzytkownika>> ListActiveAsync(UserId userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Set<SesjaUzytkownika>()
            .Where(s => s.UserId == userId && !s.Odwolana && s.WygasaO > now)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class SessionStatus(AppDbContext db, IMemoryCache cache, Microsoft.Extensions.Options.IOptions<IdentityInfrastructureOptions> options)
    : ISessionStatus
{
    public async Task<bool> IsActiveAsync(SesjaId id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ttl = options.Value.SessionStatusCacheSeconds;
        var key = $"session-active:{id.Value}";
        if (ttl > 0 && cache.TryGetValue(key, out bool cached))
        {
            return cached;
        }

        var active = await db.Set<SesjaUzytkownika>()
            .AnyAsync(s => s.Id == id && !s.Odwolana && s.WygasaO > now, cancellationToken).ConfigureAwait(false);
        if (ttl > 0)
        {
            cache.Set(key, active, TimeSpan.FromSeconds(ttl));
        }

        return active;
    }
}
