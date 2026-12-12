using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Backup;

/// <summary>Wynik eksportu: jawny ZIP (w pamięci) gotowy do zaszyfrowania, skrót manifestu i statystyki.</summary>
public sealed record WynikEksportu(
    Stream Zip, string ManifestSha256, IReadOnlyDictionary<string, long> Wiersze, bool LancuchAudytuZweryfikowany, long WpisowAudytu) : IDisposable
{
    public void Dispose() => Zip.Dispose();
}

/// <summary>
/// Eksport wszystkich danych tenanta w spójnym snapshotcie (RepeatableRead): tabele modułów (NDJSON, odszyfrowane przez transformatory),
/// pliki załączników, łańcuch audytu (z weryfikacją) i manifest z SHA-256 każdego pliku podpisany HMAC.
/// </summary>
public sealed class BackupExporter(BackupModules modules, IBackupDatabase database, IAuditArchiveVerifier verifier, IBackupJson json, IOptions<BackupOptions> options, TimeProvider time)
{
    public async Task<WynikEksportu> ExportAsync(TenantId tenant, string tenantName, Guid backupId, byte[] archiveKey, CancellationToken cancellationToken)
    {
        var opcje = options.Value;
        using var writer = new ArchiveWriter(opcje.MaksRozmiarPoRozpakowaniuBajtow, json);
        var context = new BackupTransformContext(tenant, tenant, new Dictionary<Guid, Guid>(), writer, null);
        var wiersze = new Dictionary<string, long>(StringComparer.Ordinal);
        var moduly = new List<ManifestModul>();

        await using var tx = await database.BeginAsync(snapshot: true, cancellationToken).ConfigureAwait(false);
        var schemat = await database.SchemaVersionAsync(cancellationToken).ConfigureAwait(false);

        foreach (var module in modules.Contributors)
        {
            var tabele = new List<ManifestTabela>();
            foreach (var table in module.Tables)
            {
                if (table.Mode == BackupTableMode.Excluded)
                {
                    tabele.Add(new ManifestTabela(table.Name, nameof(BackupTableMode.Excluded), 0, null));
                    continue;
                }

                var path = BackupFormat.DataPath(module.Module, table.Name);
                var rows = Transformed(database.ReadAsync(table.Name, table.OrderBy ?? table.PrimaryKey, cancellationToken), table.Transformer, context, cancellationToken);
                var count = await writer.AddNdjsonAsync(path, rows, cancellationToken).ConfigureAwait(false);
                wiersze[table.Name] = count;
                tabele.Add(new ManifestTabela(table.Name, table.Mode.ToString(), count, path));
            }

            moduly.Add(new ManifestModul(module.Module, module.ContractVersion, tabele));
        }

        // Łańcuch audytu: weryfikacja przed zapisem; archiwum zawiera pełne wpisy jako dowód.
        var audyt = new List<DataObject>();
        await foreach (var row in database.ReadAsync("audit_entries", "seq", cancellationToken).ConfigureAwait(false))
        {
            audyt.Add(row);
        }

        var weryfikacja = verifier.Verify(tenant.Value, audyt);
        await writer.AddNdjsonAsync(BackupFormat.AuditPath, ToAsync(audyt), cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        await writer.FlushFilesAsync(cancellationToken).ConfigureAwait(false);
        var manifest = new BackupManifest(
            BackupFormat.Version, schemat, backupId, tenant.Value, tenantName, time.GetUtcNow(), moduly,
            new ManifestAudytu(weryfikacja.Entries, weryfikacja.HeadSeq, weryfikacja.HeadHash, weryfikacja.Ok, BackupFormat.AuditPath),
            [.. writer.Entries.OrderBy(e => e.Sciezka, StringComparer.Ordinal)]);
        var manifestBytes = await writer.AddManifestAsync(manifest, archiveKey, cancellationToken).ConfigureAwait(false);
        var zip = writer.Finish();
        return new WynikEksportu(zip, Convert.ToHexStringLower(SHA256.HashData(manifestBytes)), wiersze, weryfikacja.Ok, weryfikacja.Entries);
    }

    private static async IAsyncEnumerable<DataObject> Transformed(
        IAsyncEnumerable<DataObject> rows, IBackupRowTransformer? transformer, BackupTransformContext context,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (transformer is not null)
            {
                await transformer.ExportAsync(row, context, cancellationToken).ConfigureAwait(false);
            }

            yield return row;
        }
    }

    private static async IAsyncEnumerable<DataObject> ToAsync(IReadOnlyList<DataObject> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }
}
