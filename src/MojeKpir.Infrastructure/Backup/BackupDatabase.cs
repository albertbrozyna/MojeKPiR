using System.Data;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Backup;

/// <summary>
/// Dostęp do tabel tenanta jako JSON przez <c>to_jsonb</c> / <c>jsonb_populate_record</c>. Nazwy tabel i kolumn sortowania pochodzą wyłącznie z kodu
/// (kontrybutorzy) i są dodatkowo walidowane; wartości zawsze jako parametry. Wszystko działa pod RLS roli aplikacji, z jawnym filtrem <c>tenant_id</c>.
/// </summary>
internal sealed partial class BackupDatabase(AppDbContext db, ITenantContext tenant) : IBackupDatabase
{
    private readonly Dictionary<string, IReadOnlySet<string>> _kolumny = new(StringComparer.Ordinal);

    public async Task<IBackupTransaction> BeginAsync(bool snapshot, CancellationToken cancellationToken)
    {
        var tx = await db.Database.BeginTransactionAsync(snapshot ? IsolationLevel.RepeatableRead : IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
        return new Transaction(tx, db);
    }

    public async IAsyncEnumerable<DataObject> ReadAsync(string table, string? orderBy, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var order = orderBy ?? "id";
        if (!Identifier().IsMatch(table) || !OrderList().IsMatch(order))
        {
            throw new ArgumentException("Niepoprawna nazwa tabeli lub kolejności.");
        }

        var rows = await BackupSql.QueryAsync(
            db,
            $"SELECT (to_jsonb(t) - 'tenant_id')::text FROM \"{table}\" t WHERE t.tenant_id = @t ORDER BY {order}",
            r => (DataObject)DataJson.Parse(r.GetString(0))!,
            cancellationToken,
            BackupSql.Uuid("t", Tenant())).ConfigureAwait(false);
        foreach (var row in rows)
        {
            yield return row;
        }
    }

    public async Task InsertAsync(string table, DataObject row, CancellationToken cancellationToken)
    {
        if (!Identifier().IsMatch(table))
        {
            throw new ArgumentException("Niepoprawna nazwa tabeli.");
        }

        row["tenant_id"] = Tenant().ToString();

        // Tylko kolumny obecne w kopii: nowsza kolumna, której starsza kopia nie zna, dostaje wartość domyślną z bazy zamiast NULL. Nazwy pochodzą z katalogu bazy, nie z archiwum.
        var dostepne = await KolumnyAsync(table, cancellationToken).ConfigureAwait(false);
        var kolumny = string.Join(", ", row.Select(p => p.Key).Where(dostepne.Contains).Select(k => $"\"{k}\""));
        await BackupSql.ExecAsync(
            db, $"INSERT INTO \"{table}\" ({kolumny}) SELECT {kolumny} FROM jsonb_populate_record(NULL::\"{table}\", @j)", cancellationToken,
            BackupSql.Jsonb("j", DataJson.Serialize(row))).ConfigureAwait(false);
    }

    public async Task<long> CountAsync(string table, string? where, CancellationToken cancellationToken)
    {
        if (!Identifier().IsMatch(table))
        {
            throw new ArgumentException("Niepoprawna nazwa tabeli.");
        }

        var filtr = where is null ? string.Empty : $" AND ({where})";
        return await BackupSql.ScalarAsync<long>(db, $"SELECT count(*) FROM \"{table}\" WHERE tenant_id = @t{filtr}", cancellationToken, BackupSql.Uuid("t", Tenant())).ConfigureAwait(false);
    }

    /// <summary>Wersja schematu = ostatnia migracja wbudowana w aplikację (rola aplikacji nie czyta historii migracji).</summary>
    public Task<string?> SchemaVersionAsync(CancellationToken cancellationToken) =>
        Task.FromResult<string?>(db.Database.GetMigrations().LastOrDefault());

    private async Task<IReadOnlySet<string>> KolumnyAsync(string table, CancellationToken cancellationToken)
    {
        if (!_kolumny.TryGetValue(table, out var kolumny))
        {
            var nazwy = await BackupSql.QueryAsync(
                db, "SELECT attname::text FROM pg_attribute WHERE attrelid = to_regclass(quote_ident(@n)) AND attnum > 0 AND NOT attisdropped", r => r.GetString(0), cancellationToken,
                BackupSql.Text("n", table)).ConfigureAwait(false);
            _kolumny[table] = kolumny = nazwy.Where(n => Identifier().IsMatch(n)).ToHashSet(StringComparer.Ordinal);
        }

        return kolumny;
    }

    private Guid Tenant() => tenant.Current?.Value ?? throw new InvalidOperationException("Kopia zapasowa wymaga kontekstu tenanta.");

    [GeneratedRegex("^[a-z][a-z0-9_]{0,62}$")]
    private static partial Regex Identifier();

    [GeneratedRegex("^[a-z][a-z0-9_]*( DESC)?(, [a-z][a-z0-9_]*( DESC)?)*$")]
    private static partial Regex OrderList();

    private sealed class Transaction(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction inner, AppDbContext db) : IBackupTransaction
    {
        private bool _done;

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            await inner.CommitAsync(cancellationToken).ConfigureAwait(false);
            _done = true;
        }

        public async Task RollbackAsync(CancellationToken cancellationToken)
        {
            if (_done)
            {
                return;
            }

            _done = true;
            await inner.RollbackAsync(cancellationToken).ConfigureAwait(false);
            db.ChangeTracker.Clear();
        }

        public async ValueTask DisposeAsync()
        {
            if (!_done)
            {
                _done = true;
                await inner.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }

            await inner.DisposeAsync().ConfigureAwait(false);
        }
    }
}
