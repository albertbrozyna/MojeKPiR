using System.Data.Common;
using System.Text.Json;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Backup;

/// <summary>Rejestr kopii i operacji restore (tabele <c>backupy</c>, <c>restore_operacje</c> z RLS); surowy SQL, bo to techniczne metadane operacji, nie agregaty domeny.</summary>
internal sealed class BackupStore(AppDbContext db, ITenantContext tenant, IIdGenerator ids) : IBackupStore
{
    private const string BackupColumns =
        "id, status, tryb_klucza, utworzono_o, utworzono_przez, rozmiar, sha256, manifest_sha256, wygasa_o, pobrano_o, blad, zakonczono_o, wiersze::text";

    private const string RestoreColumns =
        "id, status, utworzono_o, utworzono_przez, zrodlo_tenant_id, manifest_sha256, blad, zakonczono_o, wiersze::text, lancuch_audytu_zweryfikowany, wpisow_audytu";

    public Task AddBackupAsync(NowaKopia k, CancellationToken cancellationToken) =>
        BackupSql.ExecAsync(
            db,
            """
            INSERT INTO backupy (id, tenant_id, status, tryb_klucza, utworzono_o, utworzono_przez, haslo_zaszyfrowane)
            VALUES (@id, @t, 'Oczekuje', @tryb, @o, @u, @h)
            """,
            cancellationToken,
            BackupSql.Uuid("id", k.Id), BackupSql.Uuid("t", Tenant()), BackupSql.Text("tryb", k.TrybKlucza), BackupSql.Timestamp("o", k.UtworzonoO),
            BackupSql.Uuid("u", k.UtworzonoPrzez), BackupSql.Text("h", k.HasloZaszyfrowane));

    public async Task<KopiaZapasowaDto?> GetBackupAsync(Guid id, CancellationToken cancellationToken) =>
        (await BackupSql.QueryAsync(db, $"SELECT {BackupColumns} FROM backupy WHERE id = @id AND tenant_id = @t", ReadBackup, cancellationToken, BackupSql.Uuid("id", id), BackupSql.Uuid("t", Tenant())).ConfigureAwait(false)).FirstOrDefault();

    public async Task<IReadOnlyList<KopiaZapasowaDto>> ListBackupsAsync(int limit, CancellationToken cancellationToken) =>
        await BackupSql.QueryAsync(
            db, $"SELECT {BackupColumns} FROM backupy WHERE tenant_id = @t ORDER BY utworzono_o DESC, id DESC LIMIT {Math.Clamp(limit, 1, 200)}", ReadBackup, cancellationToken, BackupSql.Uuid("t", Tenant())).ConfigureAwait(false);

    public async Task<int> CountActiveBackupsAsync(CancellationToken cancellationToken) =>
        (int)await BackupSql.ScalarAsync<long>(db, "SELECT count(*) FROM backupy WHERE tenant_id = @t AND status IN ('Oczekuje', 'WToku', 'Gotowy')", cancellationToken, BackupSql.Uuid("t", Tenant())).ConfigureAwait(false);

    public async Task<ZlecenieKopii?> ClaimBackupAsync(CancellationToken cancellationToken) =>
        (await BackupSql.QueryAsync(
            db,
            """
            UPDATE backupy SET status = 'WToku'
            WHERE id = (SELECT id FROM backupy WHERE tenant_id = @t AND status = 'Oczekuje' ORDER BY utworzono_o, id LIMIT 1 FOR UPDATE SKIP LOCKED)
            RETURNING id, tryb_klucza, haslo_zaszyfrowane, utworzono_przez
            """,
            r => new ZlecenieKopii(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetGuid(3)),
            cancellationToken,
            BackupSql.Uuid("t", Tenant())).ConfigureAwait(false)).FirstOrDefault();

    public Task CompleteBackupAsync(Guid id, WynikKopii w, CancellationToken cancellationToken) =>
        BackupSql.ExecAsync(
            db,
            """
            UPDATE backupy SET status = 'Gotowy', rozmiar = @r, sha256 = @s, manifest_sha256 = @m, wygasa_o = @w, zakonczono_o = @z, wiersze = @j, haslo_zaszyfrowane = NULL
            WHERE id = @id AND tenant_id = @t
            """,
            cancellationToken,
            BackupSql.Uuid("id", id), BackupSql.Uuid("t", Tenant()), BackupSql.Bigint("r", w.Rozmiar), BackupSql.Text("s", w.Sha256), BackupSql.Text("m", w.ManifestSha256),
            BackupSql.Timestamp("w", w.WygasaO), BackupSql.Timestamp("z", w.ZakonczonoO), BackupSql.Jsonb("j", JsonSerializer.Serialize(w.Wiersze)));

    public Task FailBackupAsync(Guid id, string blad, CancellationToken cancellationToken) =>
        BackupSql.ExecAsync(
            db, "UPDATE backupy SET status = 'Blad', blad = @b, haslo_zaszyfrowane = NULL WHERE id = @id AND tenant_id = @t", cancellationToken,
            BackupSql.Uuid("id", id), BackupSql.Uuid("t", Tenant()), BackupSql.Text("b", Truncate(blad)));

    public async Task<bool> MarkDownloadedAsync(Guid id, bool jednorazowo, DateTimeOffset teraz, CancellationToken cancellationToken) =>
        await BackupSql.ExecAsync(
            db,
            $"UPDATE backupy SET pobrano_o = COALESCE(pobrano_o, @n) WHERE id = @id AND tenant_id = @t{(jednorazowo ? " AND pobrano_o IS NULL" : string.Empty)}",
            cancellationToken,
            BackupSql.Uuid("id", id), BackupSql.Uuid("t", Tenant()), BackupSql.Timestamp("n", teraz)).ConfigureAwait(false) > 0;

    public async Task<IReadOnlyList<Guid>> ExpireBackupsAsync(DateTimeOffset teraz, CancellationToken cancellationToken) =>
        await BackupSql.QueryAsync(
            db, "UPDATE backupy SET status = 'Wygasl' WHERE tenant_id = @t AND status = 'Gotowy' AND wygasa_o <= @n RETURNING id", r => r.GetGuid(0), cancellationToken,
            BackupSql.Uuid("t", Tenant()), BackupSql.Timestamp("n", teraz)).ConfigureAwait(false);

    public Task AddRestoreAsync(NowyRestore r, CancellationToken cancellationToken) =>
        BackupSql.ExecAsync(
            db,
            "INSERT INTO restore_operacje (id, tenant_id, status, utworzono_o, utworzono_przez, haslo_zaszyfrowane) VALUES (@id, @t, 'Oczekuje', @o, @u, @h)",
            cancellationToken,
            BackupSql.Uuid("id", r.Id), BackupSql.Uuid("t", Tenant()), BackupSql.Timestamp("o", r.UtworzonoO), BackupSql.Uuid("u", r.UtworzonoPrzez), BackupSql.Text("h", r.HasloZaszyfrowane));

    public async Task<OperacjaPrzywrocenia?> GetRestoreAsync(Guid id, CancellationToken cancellationToken) =>
        (await BackupSql.QueryAsync(db, $"SELECT {RestoreColumns} FROM restore_operacje WHERE id = @id AND tenant_id = @t", ReadRestore, cancellationToken, BackupSql.Uuid("id", id), BackupSql.Uuid("t", Tenant())).ConfigureAwait(false)).FirstOrDefault();

    public async Task<ZlecenieRestore?> ClaimRestoreAsync(CancellationToken cancellationToken) =>
        (await BackupSql.QueryAsync(
            db,
            """
            UPDATE restore_operacje SET status = 'WToku'
            WHERE id = (SELECT id FROM restore_operacje WHERE tenant_id = @t AND status = 'Oczekuje' ORDER BY utworzono_o, id LIMIT 1 FOR UPDATE SKIP LOCKED)
            RETURNING id, haslo_zaszyfrowane, utworzono_przez
            """,
            r => new ZlecenieRestore(r.GetGuid(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetGuid(2)),
            cancellationToken,
            BackupSql.Uuid("t", Tenant())).ConfigureAwait(false)).FirstOrDefault();

    public Task CompleteRestoreAsync(Guid id, WynikRestore w, CancellationToken cancellationToken) =>
        BackupSql.ExecAsync(
            db,
            """
            UPDATE restore_operacje SET status = 'Gotowy', zrodlo_tenant_id = @z, manifest_sha256 = @m, zakonczono_o = @k, wiersze = @j,
                   lancuch_audytu_zweryfikowany = @l, wpisow_audytu = @w, haslo_zaszyfrowane = NULL
            WHERE id = @id AND tenant_id = @t
            """,
            cancellationToken,
            BackupSql.Uuid("id", id), BackupSql.Uuid("t", Tenant()), BackupSql.Uuid("z", w.ZrodloTenantId), BackupSql.Text("m", w.ManifestSha256), BackupSql.Timestamp("k", w.ZakonczonoO),
            BackupSql.Jsonb("j", JsonSerializer.Serialize(w.Wiersze)), BackupSql.Bool("l", w.LancuchAudytuZweryfikowany), BackupSql.Bigint("w", w.WpisowAudytu));

    public Task FailRestoreAsync(Guid id, string blad, CancellationToken cancellationToken) =>
        BackupSql.ExecAsync(
            db, "UPDATE restore_operacje SET status = 'Blad', blad = @b, haslo_zaszyfrowane = NULL WHERE id = @id AND tenant_id = @t", cancellationToken,
            BackupSql.Uuid("id", id), BackupSql.Uuid("t", Tenant()), BackupSql.Text("b", Truncate(blad)));

    public async Task<bool> AnyRestoreInProgressAsync(CancellationToken cancellationToken) =>
        await BackupSql.ScalarAsync<long>(db, "SELECT count(*) FROM restore_operacje WHERE tenant_id = @t AND status IN ('Oczekuje', 'WToku')", cancellationToken, BackupSql.Uuid("t", Tenant())).ConfigureAwait(false) > 0;

    public async Task ArchiveAuditAsync(Guid restoreId, Guid sourceTenantId, IReadOnlyList<DataObject> entries, CancellationToken cancellationToken)
    {
        foreach (var entry in entries)
        {
            await BackupSql.ExecAsync(
                db,
                "INSERT INTO audyt_archiwalny (id, tenant_id, operacja_id, zrodlo_tenant_id, seq, wpis) VALUES (@id, @t, @o, @z, @s, @w)",
                cancellationToken,
                BackupSql.Uuid("id", ids.NewId()), BackupSql.Uuid("t", Tenant()), BackupSql.Uuid("o", restoreId), BackupSql.Uuid("z", sourceTenantId),
                BackupSql.Bigint("s", entry["seq"]!.GetValue<long>()), BackupSql.Jsonb("w", DataJson.Serialize(entry))).ConfigureAwait(false);
        }
    }

    private Guid Tenant() => tenant.Current?.Value ?? throw new InvalidOperationException("Operacja wymaga kontekstu tenanta.");

    private static string Truncate(string text) => text.Length <= 200 ? text : text[..200];

    private static Dictionary<string, long>? Counts(DbDataReader r, int index) =>
        r.IsDBNull(index) ? null : JsonSerializer.Deserialize<Dictionary<string, long>>(r.GetString(index));

    private static KopiaZapasowaDto ReadBackup(DbDataReader r) => new(
        r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetFieldValue<DateTimeOffset>(3), r.IsDBNull(4) ? null : r.GetGuid(4), r.IsDBNull(5) ? null : r.GetInt64(5),
        r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetFieldValue<DateTimeOffset>(8),
        r.IsDBNull(9) ? null : r.GetFieldValue<DateTimeOffset>(9), r.IsDBNull(10) ? null : r.GetString(10), r.IsDBNull(11) ? null : r.GetFieldValue<DateTimeOffset>(11), Counts(r, 12));

    private static OperacjaPrzywrocenia ReadRestore(DbDataReader r) => new(
        r.GetGuid(0), r.GetString(1), r.GetFieldValue<DateTimeOffset>(2), r.IsDBNull(3) ? null : r.GetGuid(3), r.IsDBNull(4) ? null : r.GetGuid(4),
        r.IsDBNull(5) ? null : r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetFieldValue<DateTimeOffset>(7), Counts(r, 8),
        r.IsDBNull(9) ? null : r.GetBoolean(9), r.IsDBNull(10) ? null : r.GetInt64(10));
}
