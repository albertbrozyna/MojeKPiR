using MojeKpir.Application.Backup;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Backup;

/// <summary>
/// Cykl życia tenanta: zlecenie usunięcia (<c>tenant_usuniecia</c> + status <c>DoUsuniecia</c> w rejestrze) i fizyczne usunięcie przez funkcję bazy
/// <c>purge_tenant</c> (SECURITY DEFINER, wyłącznie dla roli aplikacji; jedyna droga omijająca triggery append-only — migracja 0033).
/// </summary>
internal sealed class TenantLifecycleStore(AppDbContext db) : ITenantLifecycleStore
{
    public async Task<ZlecenieUsunieciaFirmy?> GetAsync(TenantId tenant, CancellationToken cancellationToken) =>
        (await BackupSql.QueryAsync(
            db,
            "SELECT tenant_id, zlecono_o, zlecono_przez, tryb, potwierdzona_kopia_id, potwierdzono_przejecie FROM tenant_usuniecia WHERE tenant_id = @t",
            r => new ZlecenieUsunieciaFirmy(r.GetGuid(0), r.GetFieldValue<DateTimeOffset>(1), r.GetGuid(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetGuid(4), r.GetBoolean(5)),
            cancellationToken,
            BackupSql.Uuid("t", tenant.Value)).ConfigureAwait(false)).FirstOrDefault();

    public async Task RequestDeletionAsync(ZlecenieUsunieciaFirmy z, CancellationToken cancellationToken)
    {
        await BackupSql.ExecAsync(
            db,
            """
            INSERT INTO tenant_usuniecia (tenant_id, zlecono_o, zlecono_przez, tryb, potwierdzona_kopia_id, potwierdzono_przejecie)
            VALUES (@t, @o, @u, @m, @k, @p)
            """,
            cancellationToken,
            BackupSql.Uuid("t", z.TenantId), BackupSql.Timestamp("o", z.ZleconoO), BackupSql.Uuid("u", z.ZleconoPrzez), BackupSql.Text("m", z.Tryb),
            BackupSql.Uuid("k", z.PotwierdzonaKopiaId), BackupSql.Bool("p", z.PotwierdzonoPrzejecieObowiazku)).ConfigureAwait(false);
        await BackupSql.ExecAsync(db, "UPDATE tenants SET status = 'DoUsuniecia' WHERE id = @t AND status = 'Aktywny'", cancellationToken, BackupSql.Uuid("t", z.TenantId)).ConfigureAwait(false);
    }

    public async Task CancelDeletionAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        await BackupSql.ExecAsync(db, "DELETE FROM tenant_usuniecia WHERE tenant_id = @t", cancellationToken, BackupSql.Uuid("t", tenant.Value)).ConfigureAwait(false);
        await BackupSql.ExecAsync(db, "UPDATE tenants SET status = 'Aktywny' WHERE id = @t AND status = 'DoUsuniecia'", cancellationToken, BackupSql.Uuid("t", tenant.Value)).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> ListPendingDeletionAsync(CancellationToken cancellationToken) =>
        await BackupSql.QueryAsync(db, "SELECT id FROM tenants WHERE status = 'DoUsuniecia' ORDER BY id", r => r.GetGuid(0), cancellationToken).ConfigureAwait(false);

    public async Task<long> PurgeAsync(TenantId tenant, CancellationToken cancellationToken) =>
        await BackupSql.ScalarAsync<long>(db, "SELECT purge_tenant(@t)", cancellationToken, BackupSql.Uuid("t", tenant.Value)).ConfigureAwait(false);

    public async Task<IReadOnlyList<string>> ListFileKeysAsync(CancellationToken cancellationToken) =>
        await BackupSql.QueryAsync(db, "SELECT DISTINCT klucz_obiektu FROM zalaczniki_wersje", r => r.GetString(0), cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ListBackupIdsAsync(CancellationToken cancellationToken) =>
        await BackupSql.QueryAsync(db, "SELECT id FROM backupy", r => r.GetGuid(0), cancellationToken).ConfigureAwait(false);
}
