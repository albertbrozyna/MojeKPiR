using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Security;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Backup;

public sealed record WynikImportu(
    Guid ZrodloTenantId, string ManifestSha256, IReadOnlyDictionary<string, long> Wiersze, bool LancuchAudytuZweryfikowany, long WpisowAudytu);

/// <summary>
/// Restore do pustego tenanta docelowego: walidacja archiwum (podpis, SHA-256 plików, wersje kontraktów), weryfikacja łańcucha audytu,
/// mapowanie WSZYSTKICH identyfikatorów na nowe (<c>tenant_id</c> zawsze z kontekstu, nigdy z pliku) i wstawienie wszystkiego w jednej transakcji —
/// błąd cofa całość (brak częściowych danych), a efekty poza bazą (pliki) są kompensowane.
/// </summary>
public sealed class BackupImporter(
    BackupModules modules, IBackupDatabase database, IBackupStore store, IAuditArchiveVerifier verifier, IBackupJson json, IAuditLog audit, IIdGenerator ids, IOptions<BackupOptions> options)
{
    private const int AuditBatch = 500;

    public async Task<Result<WynikImportu>> ImportAsync(
        TenantId target, Guid operationId, Guid restoringUser, Stream zip, byte[] archiveKey, CancellationToken cancellationToken)
    {
        var opcje = options.Value;
        var otwarcie = ArchiveReader.Open(zip, archiveKey, opcje, json);
        if (otwarcie.IsFailure)
        {
            return otwarcie.Error;
        }

        using var reader = otwarcie.Value;
        var manifest = reader.Manifest;
        var zgodnosc = SprawdzZgodnosc(manifest);
        if (zgodnosc is not null)
        {
            return zgodnosc;
        }

        // Łańcuch audytu z archiwum: każdy wpis przeliczany od zera, zgodność z głową zapisaną w manifeście.
        var wpisyAudytu = new List<DataObject>();
        await foreach (var wpis in reader.ReadNdjsonAsync(BackupFormat.AuditPath, cancellationToken).ConfigureAwait(false))
        {
            wpisyAudytu.Add(wpis);
        }

        var weryfikacja = verifier.Verify(manifest.ZrodloTenantId, wpisyAudytu);
        if (!weryfikacja.Ok || weryfikacja.Entries != manifest.Audyt.Wpisy || weryfikacja.HeadSeq != manifest.Audyt.OstatniSeq
            || !string.Equals(weryfikacja.HeadHash, manifest.Audyt.OstatniHash, StringComparison.Ordinal))
        {
            return BackupErrors.LancuchAudytu;
        }

        var idMap = new Dictionary<Guid, Guid>();
        var context = new BackupTransformContext(target, new TenantId(manifest.ZrodloTenantId), idMap, reader, restoringUser);
        var wiersze = new Dictionary<string, long>(StringComparer.Ordinal);

        await using var tx = await database.BeginAsync(snapshot: false, cancellationToken).ConfigureAwait(false);
        try
        {
            var niepusty = await SprawdzPustoscAsync(cancellationToken).ConfigureAwait(false);
            if (niepusty is not null)
            {
                await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                return niepusty;
            }

            var mapowanie = await ZbudujMapeAsync(reader, idMap, cancellationToken).ConfigureAwait(false);
            if (mapowanie is not null)
            {
                await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                return mapowanie;
            }

            foreach (var module in modules.Contributors)
            {
                foreach (var table in module.Tables.Where(t => t.Mode == BackupTableMode.Restore))
                {
                    var wynik = await ImportTableAsync(reader, module, table, context, idMap, restoringUser, cancellationToken).ConfigureAwait(false);
                    if (wynik.IsFailure)
                    {
                        await CofnijAsync(tx, context).ConfigureAwait(false);
                        return wynik.Error;
                    }

                    wiersze[table.Name] = wynik.Value;
                }
            }

            for (var i = 0; i < wpisyAudytu.Count; i += AuditBatch)
            {
                await store.ArchiveAuditAsync(operationId, manifest.ZrodloTenantId, wpisyAudytu.GetRange(i, Math.Min(AuditBatch, wpisyAudytu.Count - i)), cancellationToken).ConfigureAwait(false);
            }

            var manifestSha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(reader.ManifestBytes));
            await audit.AppendAsync(
                new AuditRecord(
                    AuditActorType.User, restoringUser, "backup.przywrocono", "kopia-zapasowa", manifest.KopiaId.ToString(), AuditOutcome.Success, null, null,
                    new Dictionary<string, IReadOnlyDictionary<string, string?>>
                    {
                        ["restore"] = new Dictionary<string, string?>
                        {
                            ["zrodloTenant"] = manifest.ZrodloTenantId.ToString(),
                            ["manifestSha256"] = manifestSha,
                            ["wpisowAudytu"] = wpisyAudytu.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        },
                    }),
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new WynikImportu(manifest.ZrodloTenantId, manifestSha, wiersze, true, wpisyAudytu.Count);
        }
        catch
        {
            await CofnijAsync(tx, context).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task CofnijAsync(IBackupTransaction tx, BackupTransformContext context)
    {
        await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        foreach (var compensation in context.Compensations)
        {
            try
            {
                await compensation().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // Kompensacja jest „best effort”; pozostałe obiekty-sieroty sprząta job retencji (BACKLOG O-13a-1).
            }
        }
    }

    private Error? SprawdzZgodnosc(BackupManifest manifest)
    {
        if (manifest.WersjaFormatu != BackupFormat.Version)
        {
            return BackupErrors.NiezgodnaWersja($"format {manifest.WersjaFormatu}, obsługiwany {BackupFormat.Version}");
        }

        var znane = modules.Contributors.ToDictionary(c => c.Module, StringComparer.Ordinal);
        foreach (var module in manifest.Moduly)
        {
            if (!znane.TryGetValue(module.Nazwa, out var contributor))
            {
                return BackupErrors.NiezgodnaWersja($"moduł '{module.Nazwa}' nie jest dostępny w tej instancji");
            }

            if (module.WersjaKontraktu != contributor.ContractVersion)
            {
                return BackupErrors.NiezgodnaWersja($"moduł '{module.Nazwa}': kontrakt {module.WersjaKontraktu}, obsługiwany {contributor.ContractVersion}");
            }

            foreach (var table in module.Tabele.Where(t => t.Plik is not null))
            {
                if (!contributor.Tables.Any(t => t.Name == table.Tabela))
                {
                    return BackupErrors.NiezgodnaWersja($"tabela '{table.Tabela}' nie należy do modułu '{module.Nazwa}'");
                }
            }
        }

        return manifest.Audyt.Plik is null ? BackupErrors.MalaIloscDanych("brak łańcucha audytu") : null;
    }

    private async Task<Error?> SprawdzPustoscAsync(CancellationToken cancellationToken)
    {
        foreach (var module in modules.Contributors)
        {
            foreach (var table in module.Tables.Where(t => t.Mode == BackupTableMode.Restore))
            {
                if (await database.CountAsync(table.Name, table.EmptyCheckWhere, cancellationToken).ConfigureAwait(false) > 0)
                {
                    return BackupErrors.TenantNiepusty;
                }
            }
        }

        return null;
    }

    private async Task<Error?> ZbudujMapeAsync(ArchiveReader reader, Dictionary<Guid, Guid> idMap, CancellationToken cancellationToken)
    {
        foreach (var module in modules.Contributors)
        {
            foreach (var table in module.Tables.Where(t => t.Mode == BackupTableMode.Restore && t.PrimaryKey is not null))
            {
                var path = BackupFormat.DataPath(module.Module, table.Name);
                await foreach (var row in reader.ReadNdjsonAsync(path, cancellationToken).ConfigureAwait(false))
                {
                    if (table.ImportFilter is not null && !table.ImportFilter(row))
                    {
                        continue;
                    }

                    if (!TryGuid(row[table.PrimaryKey!], out var stare) || !idMap.TryAdd(stare, ids.NewId()))
                    {
                        return BackupErrors.Uszkodzone;
                    }
                }
            }
        }

        return null;
    }

    private async Task<Result<long>> ImportTableAsync(
        ArchiveReader reader, IBackupContributor module, BackupTable table, BackupTransformContext context, Dictionary<Guid, Guid> idMap, Guid restoringUser,
        CancellationToken cancellationToken)
    {
        long count = 0;
        var path = BackupFormat.DataPath(module.Module, table.Name);
        await foreach (var row in reader.ReadNdjsonAsync(path, cancellationToken).ConfigureAwait(false))
        {
            if (table.ImportFilter is not null && !table.ImportFilter(row))
            {
                continue;
            }

            row.Remove("tenant_id");
            if (table.PrimaryKey is not null)
            {
                row[table.PrimaryKey] = idMap[Guid.Parse(row[table.PrimaryKey]!.GetValue<string>())].ToString();
            }

            foreach (var column in table.ForeignKeys)
            {
                if (!Remap(row, column, idMap, required: true))
                {
                    return BackupErrors.Niespojne;
                }
            }

            foreach (var column in table.OptionalForeignKeys)
            {
                Remap(row, column, idMap, required: false);
            }

            foreach (var column in table.UserColumns)
            {
                if (row[column] is not null)
                {
                    row[column] = restoringUser.ToString();
                }
            }

            foreach (var (kolumna, wartosc) in row)
            {
                // Pola własne przemapowuje ich transformer: zawierają też wartości jawne, których nie wolno ruszać.
                if (wartosc is DataObject or DataArray && kolumna != "pola_wlasne")
                {
                    OdwolaniaJson.Przemapuj(wartosc, idMap);
                }
            }

            if (table.Transformer is not null)
            {
                await table.Transformer.ImportAsync(row, context, cancellationToken).ConfigureAwait(false);
            }

            await database.InsertAsync(table.Name, row, cancellationToken).ConfigureAwait(false);
            count++;
        }

        return count;
    }

    private static bool Remap(DataObject row, string column, Dictionary<Guid, Guid> idMap, bool required)
    {
        switch (row[column])
        {
            case null:
                return true;
            case DataArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (!TryGuid(array[i], out var old) || !idMap.TryGetValue(old, out var nowy))
                    {
                        if (required)
                        {
                            return false;
                        }

                        continue;
                    }

                    array[i] = nowy.ToString();
                }

                return true;
            case var node:
                if (!TryGuid(node, out var guid) || !idMap.TryGetValue(guid, out var mapped))
                {
                    return !required;
                }

                row[column] = mapped.ToString();
                return true;
        }
    }

    private static bool TryGuid(DataNode? node, out Guid value)
    {
        value = default;
        return node is DataValue v && v.TryGetValue<string>(out var text) && Guid.TryParse(text, out value);
    }
}
