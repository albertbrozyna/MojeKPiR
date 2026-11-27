using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Jobs;
using Quartz;

namespace MojeKpir.Infrastructure.Jobs;

/// <summary>Rozwiązuje <see cref="IRecurringJob"/> po nazwie i wykonuje go; błąd → ponowienie z backoffem Quartz.</summary>
[DisallowConcurrentExecution]
public sealed partial class RecurringJobAdapter(IServiceProvider services, ILogger<RecurringJobAdapter> logger) : IJob
{
    public const string JobNameKey = "RecurringJobName";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var name = context.MergedJobDataMap.GetString(JobNameKey)
            ?? throw new JobExecutionException($"Brak {JobNameKey} w danych joba.");

        using var scope = services.CreateScope();
        var job = scope.ServiceProvider.GetServices<IRecurringJob>().FirstOrDefault(j => j.Name == name)
            ?? throw new JobExecutionException($"Nie znaleziono IRecurringJob o nazwie '{name}'.");

        try
        {
            await job.ExecuteAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(ex, name);
            throw new JobExecutionException($"Job '{name}' zakończył się błędem.", ex) { RefireImmediately = false };
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Job cykliczny {JobName} zakończył się błędem")]
    private partial void LogFailed(Exception ex, string jobName);
}
