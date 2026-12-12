using MojeKpir.Application.Biuro;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Infrastructure.Biuro;

/// <summary>
/// Dostęp POCHODNY operatora biura do firmy klienta (ADR-063). Rozstrzygany przy KAŻDYM żądaniu, bez cache: aktywny operator × aktywne powiązanie (zgoda obu stron, bez odwołania)
/// × wpis macierzy (osoba albo grupa) ∩ sufit ról właściciela firmy. Uprawnienia = role firmy (jedno źródło prawdy RBAC) pomniejszone o uprawnienia
/// „tylko właściciel”; rola Owner jest wykluczona zawsze. Wynik zawsze „uprzywilejowany” (wymusza MFA).
/// </summary>
internal sealed class BiuroDerivedAccessSource(
    ICzlonekBiuraRepository members, IPowiazanieRepository links, IDostepKlientaRepository grants, IRolaRepository roles, PermissionCatalog catalog, IOfficeAccessContext office)
    : IDerivedAccessSource
{
    private (TenantId Tenant, UserId User, DerivedAccess? Result)? _memo;

    public async Task<DerivedAccess?> ResolveAsync(TenantId tenant, UserId user, CancellationToken cancellationToken)
    {
        if (_memo is { } m && m.Tenant == tenant && m.User == user)
        {
            return m.Result;
        }

        var result = await ResolveCoreAsync(tenant, user, cancellationToken).ConfigureAwait(false);
        _memo = (tenant, user, result);
        if (result is not null)
        {
            office.Mark(result.OfficeId, result.OperatorId);
        }

        return result;
    }

    private async Task<DerivedAccess?> ResolveCoreAsync(TenantId tenant, UserId user, CancellationToken cancellationToken)
    {
        var memberships = (await members.ListForUserAsync(user, cancellationToken).ConfigureAwait(false)).Where(x => x.JestAktywny).ToList();
        if (memberships.Count == 0)
        {
            return null;
        }

        var active = (await links.ListByTenantAsync(tenant, cancellationToken).ConfigureAwait(false)).Where(p => p.JestAktywne).ToList();
        if (active.Count == 0)
        {
            return null;
        }

        var allGrants = await grants.ListByTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
        var roleIds = new HashSet<Guid>();
        Guid? officeId = null;
        foreach (var member in memberships.OrderBy(x => x.BiuroId.Value))
        {
            foreach (var link in active.Where(p => p.BiuroId == member.BiuroId))
            {
                var effective = MacierzDostepu.RoleOperatora(member, link, allGrants);
                if (effective.Count > 0)
                {
                    officeId ??= member.BiuroId.Value;
                    roleIds.UnionWith(effective);
                }
            }
        }

        if (roleIds.Count == 0 || officeId is null)
        {
            return null;
        }

        var assigned = (await roles.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => roleIds.Contains(r.Id.Value) && r.KodSzablonu != SystemRoles.Owner)
            .ToList();
        var ownerOnly = catalog.All.Where(d => d.Tags.HasFlag(PermissionTags.TylkoWlasciciel)).Select(d => d.Kod).ToHashSet(StringComparer.Ordinal);
        var codes = assigned.SelectMany(r => r.Uprawnienia)
            .Where(c => catalog.Contains(c) && !ownerOnly.Contains(c))
            .ToHashSet(StringComparer.Ordinal);
        return assigned.Count == 0
            ? null
            : new DerivedAccess(new EffectivePermissions(codes, assigned.Select(r => r.Id.Value).ToList(), Privileged: true), officeId.Value, user.Value);
    }
}
