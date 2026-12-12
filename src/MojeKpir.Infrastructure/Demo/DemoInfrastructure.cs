using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Demo;
using MojeKpir.Infrastructure.Identity;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Demo;

/// <summary>Stan demo na kontach użytkowników (tabele globalne): liczba kont spoza demo i znacznik ukończenia (claim konta demo).</summary>
internal sealed class DemoStateStore(AppDbContext db) : IDemoStateStore
{
    internal const string MarkerClaim = "mojekpir:demo";

    public async Task<DemoInspection> InspectAsync(string ownerEmail, CancellationToken cancellationToken)
    {
        var normalized = ownerEmail.ToUpperInvariant();
        var foreign = await db.Set<AppUser>().CountAsync(u => u.NormalizedEmail != normalized, cancellationToken).ConfigureAwait(false);
        var demo = await db.Set<AppUser>().Where(u => u.NormalizedEmail == normalized).Select(u => u.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var marked = demo.Count > 0
            && await db.Set<IdentityUserClaim<Guid>>().AnyAsync(c => c.UserId == demo[0] && c.ClaimType == MarkerClaim, cancellationToken).ConfigureAwait(false);
        return new DemoInspection(foreign, demo.Count > 0, marked);
    }

    public async Task MarkSeededAsync(string ownerEmail, CancellationToken cancellationToken)
    {
        var normalized = ownerEmail.ToUpperInvariant();
        var id = await db.Set<AppUser>().Where(u => u.NormalizedEmail == normalized).Select(u => u.Id).SingleAsync(cancellationToken).ConfigureAwait(false);
        db.Set<IdentityUserClaim<Guid>>().Add(new IdentityUserClaim<Guid> { UserId = id, ClaimType = MarkerClaim, ClaimValue = "seeded" });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public static class DemoInfrastructureExtensions
{
    internal static IServiceCollection AddDemoInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IDemoStateStore, DemoStateStore>();
        return services;
    }
}
