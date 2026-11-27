using Microsoft.EntityFrameworkCore;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Tenancy;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Tenancy;

internal sealed class TenantRepository(AppDbContext db) : ITenantRepository
{
    public void Add(Tenant tenant) => db.Set<Tenant>().Add(tenant);

    public async Task<Tenant?> GetAsync(TenantId id, CancellationToken cancellationToken) =>
        await db.Set<Tenant>().FirstOrDefaultAsync(t => t.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ListIdsAsync(CancellationToken cancellationToken) =>
        (await db.Set<Tenant>().Select(t => t.Id).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(i => i.Value).ToList();

    public async Task<IReadOnlyList<MojaFirma>> ListForUserAsync(UserId userId, CancellationToken cancellationToken)
    {
        // Członkostwa użytkownika we wszystkich firmach: filtr EF wyłączony, dostęp zapewnia polityka RLS po app.current_user.
        var rows = await db.Set<Czlonkostwo>().IgnoreQueryFilters()
            .Where(c => c.UserId == userId)
            .Join(db.Set<Tenant>(), c => c.TenantId, t => t.Id, (c, t) => new { t.Id, t.Nazwa, TenantStatus = t.Status, MemberStatus = c.Status })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(r => new MojaFirma(r.Id.Value, r.Nazwa, r.TenantStatus, r.MemberStatus)).ToList();
    }
}

internal sealed class CzlonkostwoRepository(AppDbContext db) : ICzlonkostwoRepository
{
    public void Add(Czlonkostwo czlonkostwo) => db.Set<Czlonkostwo>().Add(czlonkostwo);

    public void Remove(Czlonkostwo czlonkostwo) => db.Set<Czlonkostwo>().Remove(czlonkostwo);

    public async Task<Czlonkostwo?> GetAsync(UserId userId, CancellationToken cancellationToken) =>
        await db.Set<Czlonkostwo>().FirstOrDefaultAsync(c => c.UserId == userId, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Czlonkostwo>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<Czlonkostwo>().OrderBy(c => c.DolaczonoO).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> CountActiveWithRoleAsync(RolaId rola, CancellationToken cancellationToken)
    {
        var id = rola.Value;
        return await db.Set<Czlonkostwo>()
            .CountAsync(c => c.Status == StatusCzlonkostwa.Aktywne && EF.Property<List<Guid>>(c, "_role").Contains(id), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> AnyWithRoleAsync(RolaId rola, CancellationToken cancellationToken)
    {
        var id = rola.Value;
        return await db.Set<Czlonkostwo>()
            .AnyAsync(c => EF.Property<List<Guid>>(c, "_role").Contains(id), cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> CountForUserAsync(UserId userId, CancellationToken cancellationToken) =>
        await db.Set<Czlonkostwo>().IgnoreQueryFilters().CountAsync(c => c.UserId == userId, cancellationToken).ConfigureAwait(false);
}

internal sealed class RolaRepository(AppDbContext db) : IRolaRepository
{
    public void Add(Rola rola) => db.Set<Rola>().Add(rola);

    public void Remove(Rola rola) => db.Set<Rola>().Remove(rola);

    public async Task<Rola?> GetAsync(RolaId id, CancellationToken cancellationToken) =>
        await db.Set<Rola>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<Rola?> GetByTemplateAsync(string kodSzablonu, CancellationToken cancellationToken) =>
        await db.Set<Rola>().FirstOrDefaultAsync(r => r.KodSzablonu == kodSzablonu, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Rola>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<Rola>().OrderBy(r => r.Nazwa).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> NameExistsAsync(string nazwa, RolaId? except, CancellationToken cancellationToken)
    {
        var exceptId = except ?? default;
        return await db.Set<Rola>().AnyAsync(r => r.Nazwa == nazwa && r.Id != exceptId, cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class ZaproszenieRepository(AppDbContext db) : IZaproszenieRepository
{
    public void Add(Zaproszenie zaproszenie) => db.Set<Zaproszenie>().Add(zaproszenie);

    public async Task<Zaproszenie?> GetAsync(ZaproszenieId id, CancellationToken cancellationToken) =>
        await db.Set<Zaproszenie>().FirstOrDefaultAsync(z => z.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<Zaproszenie?> GetByTokenHashAsync(string hash, CancellationToken cancellationToken) =>
        await db.Set<Zaproszenie>().FirstOrDefaultAsync(z => z.TokenHash == hash, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Zaproszenie>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<Zaproszenie>().OrderByDescending(z => z.UtworzonoO).ToListAsync(cancellationToken).ConfigureAwait(false);
}
