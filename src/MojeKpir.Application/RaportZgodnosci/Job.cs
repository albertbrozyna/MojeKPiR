using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.RaportZgodnosci;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.RaportZgodnosci;

/// <summary>
/// Przetwarza kolejkę raportów zgodności wszystkich firm: osobny zakres DI, kontekst tenanta (RLS) i transakcja na każde zlecenie. Błąd zlecenia wycofuje jego transakcję
/// i kończy je w nowej statusem „Blad” z kodem bez treści danych — nie blokuje kolejki i nie zapętla ponawiania.
/// </summary>
public sealed partial class RaportZgodnosciJobRunner(IServiceScopeFactory scopes, ILogger<RaportZgodnosciJobRunner> logger)
{
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> tenantIds;
        using (var scope = scopes.CreateScope())
        {
            tenantIds = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        var total = 0;
        foreach (var tenantId in tenantIds)
        {
            try
            {
                total += await RunTenantAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogTenantFailed(ex, tenantId);
            }
        }

        return total;
    }

    private async Task<int> RunTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        IReadOnlyList<ZlecenieRaportuZgodnosciId> ids;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(tenantId, null);
            var options = sp.GetRequiredService<IOptions<RaportZgodnosciOptions>>().Value;
            var repo = sp.GetRequiredService<IRaportZgodnosciRepository>();
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginAsync(cancellationToken).ConfigureAwait(false);
            await repo.ExpireAsync(sp.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken).ConfigureAwait(false);
            ids = [.. (await repo.PendingAsync(options.ZlecenNaPrzebieg, cancellationToken).ConfigureAwait(false)).Select(z => z.Id)];
            await uow.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var id in ids)
        {
            if (!await TryRunAsync(tenantId, id, cancellationToken).ConfigureAwait(false))
            {
                await FailAsync(tenantId, id, cancellationToken).ConfigureAwait(false);
            }
        }

        return ids.Count;
    }

    private async Task<bool> TryRunAsync(TenantId tenantId, ZlecenieRaportuZgodnosciId id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenantId, null);
        var uow = sp.GetRequiredService<IUnitOfWork>();
        await uow.BeginAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var repo = sp.GetRequiredService<IRaportZgodnosciRepository>();
            if (await repo.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { Status: StatusRaportuZgodnosci.Oczekuje } zlecenie)
            {
                await uow.CommitAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }

            zlecenie.RozpocznijWToku();
            var options = sp.GetRequiredService<IOptions<RaportZgodnosciOptions>>().Value;
            var wynik = await sp.GetRequiredService<GeneratorPakietuZgodnosci>().GenerateAsync(zlecenie, cancellationToken).ConfigureAwait(false);
            var teraz = sp.GetRequiredService<TimeProvider>().GetUtcNow();
            zlecenie.Zakoncz(wynik, teraz, teraz.AddHours(options.WaznoscGodzin));
            await sp.GetRequiredService<IAuditLog>().AppendIndependentAsync(
                new AuditRecord(
                    AuditActorType.System, null, "raport-zgodnosci.wygenerowano", "raport-zgodnosci", id.Value.ToString(), AuditOutcome.Success,
                    wynik.Kompletny ? null : "niekompletny", null, null),
                tenantId, zlecenie.UtworzylId, cancellationToken).ConfigureAwait(false);
            await uow.CommitAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogZlecenieFailed(ex, id.Value);
            await uow.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            return false;
        }
    }

    private async Task FailAsync(TenantId tenantId, ZlecenieRaportuZgodnosciId id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenantId, null);
        var uow = sp.GetRequiredService<IUnitOfWork>();
        await uow.BeginAsync(cancellationToken).ConfigureAwait(false);
        if (await sp.GetRequiredService<IRaportZgodnosciRepository>().GetAsync(id, cancellationToken).ConfigureAwait(false) is { } zlecenie)
        {
            var teraz = sp.GetRequiredService<TimeProvider>().GetUtcNow();
            zlecenie.Niepowodzenie("raport_zgodnosci.blad_wewnetrzny", teraz, teraz.AddHours(sp.GetRequiredService<IOptions<RaportZgodnosciOptions>>().Value.WaznoscGodzin));
        }

        await uow.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Job raportu zgodności dla firmy {TenantId} zakończył się błędem")]
    private partial void LogTenantFailed(Exception ex, Guid tenantId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Generowanie raportu zgodności {RaportId} nie powiodło się")]
    private partial void LogZlecenieFailed(Exception ex, Guid raportId);
}

/// <summary>Job cykliczny kolejki raportów zgodności (Quartz, klaster: <c>DisallowConcurrentExecution</c>).</summary>
internal sealed class PrzetwarzanieRaportowZgodnosciJob(IServiceScopeFactory scopes, IOptions<RaportZgodnosciOptions> options) : IRecurringJob
{
    public string Name => "raport-zgodnosci-kolejka";

    public string CronExpression => options.Value.KolejkaCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RaportZgodnosciJobRunner>().RunOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}
