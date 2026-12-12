using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Backup;

/// <summary>Wykonuje zlecenia kopii i restore bieżącego tenanta (kontekst tenanta ustawia <see cref="BackupJobRunner"/>); błąd jednej operacji nie zatrzymuje kolejki.</summary>
internal sealed partial class BackupProcessor(
    IBackupStore store, BackupExporter exporter, BackupImporter importer, IBackupCipher cipher, IBackupSink sink, IFieldEncryptor encryptor,
    ITenantRepository tenants, ITenantContext tenant, IAuditLog audit, IOptions<BackupOptions> options, TimeProvider time, ILogger<BackupProcessor> logger)
{
    public async Task<int> ProcessAsync(CancellationToken cancellationToken)
    {
        var done = 0;
        while (await store.ClaimBackupAsync(cancellationToken).ConfigureAwait(false) is { } kopia)
        {
            await RunBackupAsync(kopia, cancellationToken).ConfigureAwait(false);
            done++;
        }

        while (await store.ClaimRestoreAsync(cancellationToken).ConfigureAwait(false) is { } restore)
        {
            await RunRestoreAsync(restore, cancellationToken).ConfigureAwait(false);
            done++;
        }

        return done;
    }

    private async Task RunBackupAsync(ZlecenieKopii zlecenie, CancellationToken cancellationToken)
    {
        var tenantId = tenant.Current!.Value;
        try
        {
            var firma = await tenants.GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
            var haslo = zlecenie.HasloZaszyfrowane is null
                ? null
                : await encryptor.DecryptAsync(zlecenie.HasloZaszyfrowane, BackupSupport.HasloContext(tenantId, zlecenie.Id), cancellationToken).ConfigureAwait(false);
            var klucz = await cipher.CreateKeyAsync(tenantId, zlecenie.Id, haslo, cancellationToken).ConfigureAwait(false);
            using var eksport = await exporter.ExportAsync(tenantId, firma?.Nazwa ?? string.Empty, zlecenie.Id, klucz.Key, cancellationToken).ConfigureAwait(false);

            await using var szyfrogram = new HashingReadStream(cipher.Encrypt(eksport.Zip, klucz));
            await sink.WriteAsync(tenantId, "backup", zlecenie.Id, szyfrogram, cancellationToken).ConfigureAwait(false);
            if (szyfrogram.Total > options.Value.MaksRozmiarBajtow)
            {
                await sink.DeleteAsync(tenantId, "backup", zlecenie.Id, CancellationToken.None).ConfigureAwait(false);
                await store.FailBackupAsync(zlecenie.Id, BackupErrors.ZaDuze.Code, cancellationToken).ConfigureAwait(false);
                return;
            }

            var teraz = time.GetUtcNow();
            await store.CompleteBackupAsync(
                zlecenie.Id,
                new WynikKopii(szyfrogram.Total, szyfrogram.FinishHash(), eksport.ManifestSha256, teraz.AddHours(options.Value.WaznoscGodzin), teraz, eksport.Wiersze),
                cancellationToken).ConfigureAwait(false);
            await audit.AppendIndependentAsync(
                new AuditRecord(AuditActorType.System, null, "backup.utworzono", "kopia-zapasowa", zlecenie.Id.ToString(), AuditOutcome.Success, eksport.LancuchAudytuZweryfikowany ? null : "lancuch_audytu_niezweryfikowany", null, null),
                tenantId, zlecenie.UtworzonoPrzez, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogBackupFailed(ex, zlecenie.Id);
            await sink.DeleteAsync(tenantId, "backup", zlecenie.Id, CancellationToken.None).ConfigureAwait(false);
            await store.FailBackupAsync(zlecenie.Id, ex is BackupLimitException ? BackupErrors.ZaDuzoPoRozpakowaniu.Code : "backup.blad_wewnetrzny", CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task RunRestoreAsync(ZlecenieRestore zlecenie, CancellationToken cancellationToken)
    {
        var tenantId = tenant.Current!.Value;
        try
        {
            var archiwum = await sink.OpenReadAsync(tenantId, "restore", zlecenie.Id, cancellationToken).ConfigureAwait(false);
            if (archiwum is null || zlecenie.UtworzonoPrzez is not { } uzytkownik)
            {
                await store.FailRestoreAsync(zlecenie.Id, "backup.brak_pliku", cancellationToken).ConfigureAwait(false);
                return;
            }

            await using (archiwum.ConfigureAwait(false))
            {
                var haslo = zlecenie.HasloZaszyfrowane is null
                    ? null
                    : await encryptor.DecryptAsync(zlecenie.HasloZaszyfrowane, BackupSupport.HasloContext(tenantId, zlecenie.Id), cancellationToken).ConfigureAwait(false);
                OtwarteArchiwum otwarte;
                try
                {
                    otwarte = await cipher.OpenAsync(archiwum, haslo, options.Value.MaksRozmiarPoRozpakowaniuBajtow, cancellationToken).ConfigureAwait(false);
                }
                catch (BackupCryptoException)
                {
                    await store.FailRestoreAsync(zlecenie.Id, BackupErrors.ZleHaslo.Code, cancellationToken).ConfigureAwait(false);
                    return;
                }
                catch (BackupLimitException)
                {
                    await store.FailRestoreAsync(zlecenie.Id, BackupErrors.ZaDuzoPoRozpakowaniu.Code, cancellationToken).ConfigureAwait(false);
                    return;
                }

                await using (otwarte.Zip.ConfigureAwait(false))
                {
                    var wynik = await importer.ImportAsync(tenantId, zlecenie.Id, uzytkownik, otwarte.Zip, otwarte.Key, cancellationToken).ConfigureAwait(false);
                    if (wynik.IsFailure)
                    {
                        await store.FailRestoreAsync(zlecenie.Id, wynik.Error.Code, cancellationToken).ConfigureAwait(false);
                        return;
                    }

                    var w = wynik.Value;
                    await store.CompleteRestoreAsync(
                        zlecenie.Id, new WynikRestore(w.ZrodloTenantId, w.ManifestSha256, time.GetUtcNow(), w.Wiersze, w.LancuchAudytuZweryfikowany, w.WpisowAudytu), cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogRestoreFailed(ex, zlecenie.Id);
            await store.FailRestoreAsync(zlecenie.Id, ex is InvalidDataException ? BackupErrors.Uszkodzone.Code : "backup.blad_wewnetrzny", CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            await sink.DeleteAsync(tenantId, "restore", zlecenie.Id, CancellationToken.None).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Tworzenie kopii zapasowej {BackupId} nie powiodło się")]
    private partial void LogBackupFailed(Exception ex, Guid backupId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Przywracanie kopii {RestoreId} nie powiodło się")]
    private partial void LogRestoreFailed(Exception ex, Guid restoreId);
}

/// <summary>Przetwarza kolejki kopii i restore wszystkich tenantów (po jednym zakresie na tenanta; kontekst RLS ustawiany per tenant).</summary>
public sealed class BackupJobRunner(IServiceScopeFactory scopes)
{
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> tenantIds;
        using (var scope = scopes.CreateScope())
        {
            tenantIds = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        var processed = 0;
        foreach (var tenantId in tenantIds)
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new TenantId(tenantId), null);
            processed += await sp.GetRequiredService<BackupProcessor>().ProcessAsync(cancellationToken).ConfigureAwait(false);
        }

        return processed;
    }
}

/// <summary>Job cykliczny kolejki kopii/restore (Quartz, klaster: <c>DisallowConcurrentExecution</c>; zlecenia przejmowane atomowo).</summary>
internal sealed class PrzetwarzanieKopiiJob(IServiceScopeFactory scopes, IOptions<BackupOptions> options) : IRecurringJob
{
    public string Name => "backup-kolejka";

    public string CronExpression => options.Value.KolejkaCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BackupJobRunner>().RunOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}
