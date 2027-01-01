using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>Zapisuje przychód z faktur kasowych niezapłaconych do upływu okresu z art. 14c ust. 2 pkt 1 ustawy o PIT. Wielokrotne uruchomienie nic nie zmienia.</summary>
public sealed partial class UplywTerminuKasowego(IUjeciaKasoweRepository ujecia, KsiegowanieKasowe kasowe, IBusinessCalendar kalendarz, ILogger<UplywTerminuKasowego> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        // Długość okresu wynika z reguły dnia wystawienia; rok to najkrótszy okres, jaki reguła dopuszcza, więc wybór jest z zapasem.
        foreach (var r in await ujecia.NiezaplaconeAsync(kalendarz.Today().AddYears(-1), cancellationToken).ConfigureAwait(false))
        {
            if (await kasowe.UzgodnijAsync(r, cancellationToken).ConfigureAwait(false) is { IsFailure: true } brak)
            {
                LogBrakKursu(r.Id.Value, brak.Error.Code);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Nie ustalono kursu dla faktury kasowej po terminie, rozrachunek {RozrachunekId}: {Kod}; kolejna próba jutro")]
    private partial void LogBrakKursu(Guid rozrachunekId, string kod);
}

/// <summary>Każda firma w osobnym zakresie i transakcji; błąd jednej nie zatrzymuje pozostałych.</summary>
internal sealed partial class UplywTerminuKasowegoJob(IServiceScopeFactory scopes, ILogger<UplywTerminuKasowegoJob> logger) : IRecurringJob
{
    public string Name => "metoda-kasowa-termin";

    public string CronExpression => "0 40 2 * * ?";

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> firmy;
        using (var scope = scopes.CreateScope())
        {
            firmy = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var firma in firmy)
        {
            await using var scope = scopes.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new TenantId(firma), null);
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await sp.GetRequiredService<UplywTerminuKasowego>().RunAsync(cancellationToken).ConfigureAwait(false);
                await uow.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await uow.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                LogFirma(ex, firma);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Sprawdzenie terminu metody kasowej firmy {TenantId} zakończyło się błędem")]
    private partial void LogFirma(Exception ex, Guid tenantId);
}
