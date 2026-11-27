using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Application.Tenancy.Jobs;

/// <summary>
/// Synchronizuje role systemowe wszystkich tenantów z katalogiem uprawnień (nowe uprawnienia modułów trafiają do ról systemowych
/// wg konwencji szablonów; role własne nigdy nie są zmieniane automatycznie). Uruchamiane przy starcie aplikacji.
/// </summary>
public sealed class SystemRoleSynchronizer(IServiceScopeFactory scopes, PermissionCatalog catalog, IEnumerable<IRoleTemplate> templates)
{
    /// <summary>Zwraca liczbę zmienionych ról.</summary>
    public async Task<int> SyncAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> tenantIds;
        using (var scope = scopes.CreateScope())
        {
            tenantIds = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        var changed = 0;
        var byCode = templates.ToDictionary(t => t.Kod, StringComparer.Ordinal);
        foreach (var tenantId in tenantIds)
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new(tenantId), null);
            var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var roles = await sp.GetRequiredService<IRolaRepository>().ListAsync(cancellationToken).ConfigureAwait(false);
                foreach (var role in roles.Where(r => r.KodSzablonu is not null && byCode.ContainsKey(r.KodSzablonu)))
                {
                    var expected = byCode[role.KodSzablonu!].Select(catalog);
                    role.SynchronizujSystemowa(expected);
                    if (role.DomainEvents.Count > 0)
                    {
                        changed++;
                    }
                }

                await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }

        return changed;
    }
}
