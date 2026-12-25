using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Infrastructure.Tenancy;

/// <summary>Zapis do obcego tenanta (lub bez kontekstu) — naruszenie izolacji; nigdy nie jest cichą operacją.</summary>
public sealed class CrossTenantWriteException(string message) : InvalidOperationException(message);

/// <summary>Po każdym otwarciu połączenia ustawia <c>app.current_tenant</c>/<c>app.current_user</c> (pusty string przy braku) — baza dla polityk RLS.</summary>
internal sealed class TenantConnectionInterceptor(ITenantContext tenant) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = Build(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        var command = Build(connection);
        await using (command.ConfigureAwait(false))
        {
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private DbCommand Build(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.current_tenant', @t, false), set_config('app.current_user', @u, false)";
        var t = command.CreateParameter();
        t.ParameterName = "t";
        t.Value = tenant.Current?.Value.ToString() ?? string.Empty;
        var u = command.CreateParameter();
        u.ParameterName = "u";
        u.Value = tenant.User?.Value.ToString() ?? string.Empty;
        command.Parameters.Add(t);
        command.Parameters.Add(u);
        return command;
    }
}

/// <summary>Ustawia <c>TenantId</c> dla pustych nowych encji, blokuje zapis do obcego tenanta, unieważnia cache uprawnień po zapisie.</summary>
internal sealed partial class TenantSaveChangesInterceptor(ITenantContext tenant, PermissionCache cache, IZdarzeniaBezpieczenstwa zdarzenia, ILogger<TenantSaveChangesInterceptor> logger)
    : SaveChangesInterceptor
{
    private readonly HashSet<Guid> _dirtyTenants = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Inspect(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Inspect(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Flush();
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Flush();
        return ValueTask.FromResult(result);
    }

    private void Flush()
    {
        foreach (var id in _dirtyTenants)
        {
            cache.InvalidateTenant(id);
        }

        _dirtyTenants.Clear();
    }

    private void Inspect(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (entry.Entity is not ITenantOwned owned)
            {
                continue;
            }

            var entryTenant = owned.TenantId;
            if (entry.State == EntityState.Added && entryTenant.Value == Guid.Empty && tenant.Current is { } current)
            {
                entry.Property(nameof(ITenantOwned.TenantId)).CurrentValue = current;
                entryTenant = current;
            }

            if (tenant.Current is not { } ctx || ctx != entryTenant)
            {
                zdarzenia.Zglos(ZdarzenieBezpieczenstwa.NaruszenieIzolacji, "zapis_poza_firma", entry.Metadata.ClrType.Name, tenant.User?.Value);
                LogViolation(entry.Metadata.ClrType.Name, entry.State.ToString());
                throw new CrossTenantWriteException($"Zapis encji {entry.Metadata.ClrType.Name} poza kontekstem bieżącego tenanta.");
            }

            if (entry.Entity is Czlonkostwo or Rola)
            {
                _dirtyTenants.Add(entryTenant.Value);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Naruszenie izolacji tenantów: zapis {Entity} ({State}) poza kontekstem tenanta.")]
    private partial void LogViolation(string entity, string state);
}
