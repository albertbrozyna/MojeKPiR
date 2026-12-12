using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.Tenancy;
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
    ITenantContext tenant, ICzlonkostwoRepository members, IRolaRepository roles, IKluczApiRepository apiKeys, ICurrentUser user, TimeProvider time,
    PermissionCache cache, IEnumerable<MojeKpir.Application.Biuro.IDerivedAccessSource> derivedSources) : ICurrentPermissions
{
    public async Task<EffectivePermissions?> GetAsync(CancellationToken cancellationToken)
    {
        var baseline = await GetForMemberAsync(cancellationToken).ConfigureAwait(false) ?? await GetDerivedAsync(cancellationToken).ConfigureAwait(false);
        if (baseline is null || !user.IsApiKey)
        {
            return baseline;
        }

        // Klucz API: uprawnienia = zakres klucza ∩ bieżące uprawnienia twórcy (odebranie roli twórcy ogranicza klucz); klucz musi być aktywny.
        var key = user.ApiKeyId is { } keyId ? await apiKeys.GetAsync(new KluczApiId(keyId), cancellationToken).ConfigureAwait(false) : null;
        return key is null || !key.JestAktywny(time.GetUtcNow())
            ? null
            : new EffectivePermissions(baseline.Codes.Intersect(key.Uprawnienia, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal), baseline.RoleIds);
    }

    /// <summary>Dostęp pochodny operatora biura (ADR-063): bez cache — odwołanie powiązania/zgody działa od następnego żądania. Klucze API nigdy go nie dostają.</summary>
    private async Task<EffectivePermissions?> GetDerivedAsync(CancellationToken cancellationToken)
    {
        if (user.IsApiKey || tenant.Current is not { } tenantId || tenant.User is not { } userId)
        {
            return null;
        }

        foreach (var source in derivedSources)
        {
            if (await source.ResolveAsync(tenantId, userId, cancellationToken).ConfigureAwait(false) is { } derived)
            {
                return derived.Permissions;
            }
        }

        return null;
    }

    private async Task<EffectivePermissions?> GetForMemberAsync(CancellationToken cancellationToken)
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
                assigned.Select(r => r.Id.Value).ToList(),
                assigned.Any(r => r.KodSzablonu is SystemRoles.Owner or SystemRoles.Accountant));
        }

        if (cache.Enabled)
        {
            cache.Set(tenantId, userId, result);
        }

        return result;
    }
}
