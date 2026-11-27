namespace MojeKpir.Application.Abstractions.Jobs;

/// <summary>Job cykliczny uruchamiany przez harmonogram (Quartz, 01c). Musi być idempotentny.</summary>
public interface IRecurringJob
{
    string Name { get; }

    /// <summary>Wyrażenie cron (Quartz).</summary>
    string CronExpression { get; }

    Task ExecuteAsync(CancellationToken cancellationToken);
}
