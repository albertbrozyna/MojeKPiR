using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Infrastructure.Tenancy;

public sealed class TenancyInfrastructureOptions
{
    /// <summary>TTL cache uprawnień (0 = wyłączony). Inne instancje widzą zmianę najpóźniej po TTL.</summary>
    public int PermissionCacheSeconds { get; set; } = 30;
}

/// <summary>Cache efektywnych uprawnień z wersjonowaniem per tenant — zapis członkostw/ról natychmiast unieważnia wpisy w tym procesie.</summary>
internal sealed class PermissionCache(IMemoryCache cache, IOptions<TenancyInfrastructureOptions> options)
{
    private readonly ConcurrentDictionary<Guid, int> _versions = new();

    public bool Enabled => options.Value.PermissionCacheSeconds > 0;

    public void InvalidateTenant(Guid tenantId) => _versions.AddOrUpdate(tenantId, 1, (_, v) => v + 1);

    public bool TryGet(TenantId tenant, UserId user, out EffectivePermissions? value) =>
        cache.TryGetValue(Key(tenant, user), out value);

    public void Set(TenantId tenant, UserId user, EffectivePermissions? value) =>
        cache.Set(Key(tenant, user), value, TimeSpan.FromSeconds(options.Value.PermissionCacheSeconds));

    private string Key(TenantId tenant, UserId user) =>
        $"perm:{tenant.Value:N}:{user.Value:N}:{_versions.GetValueOrDefault(tenant.Value)}";
}

internal sealed class CurrentPermissions(
    ITenantContext tenant, ICzlonkostwoRepository members, IRolaRepository roles, PermissionCache cache) : ICurrentPermissions
{
    public async Task<EffectivePermissions?> GetAsync(CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId || tenant.User is not { } userId)
        {
            return null;
        }

        if (cache.Enabled && cache.TryGet(tenantId, userId, out var cached))
        {
            return cached;
        }

        var member = await members.GetAsync(userId, cancellationToken).ConfigureAwait(false);
        EffectivePermissions? result = null;
        if (member is { JestAktywne: true })
        {
            var all = await roles.ListAsync(cancellationToken).ConfigureAwait(false);
            var assigned = all.Where(r => member.Role.Contains(r.Id.Value)).ToList();
            result = new EffectivePermissions(
                assigned.SelectMany(r => r.Uprawnienia).ToHashSet(StringComparer.Ordinal),
                assigned.Select(r => r.Id.Value).ToList());
        }

        if (cache.Enabled)
        {
            cache.Set(tenantId, userId, result);
        }

        return result;
    }
}
