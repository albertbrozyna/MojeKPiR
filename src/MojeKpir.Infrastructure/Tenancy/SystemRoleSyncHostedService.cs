using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Tenancy.Jobs;

namespace MojeKpir.Infrastructure.Tenancy;

/// <summary>Przy starcie synchronizuje role systemowe z katalogiem uprawnień; błąd nie przerywa startu (logowany, ponowi się przy kolejnym).</summary>
internal sealed partial class SystemRoleSyncHostedService(SystemRoleSynchronizer synchronizer, ILogger<SystemRoleSyncHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var changed = await synchronizer.SyncAsync(cancellationToken).ConfigureAwait(false);
            LogSynced(changed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Zsynchronizowano role systemowe (zmienione role: {Changed}).")]
    private partial void LogSynced(int changed);

    [LoggerMessage(Level = LogLevel.Error, Message = "Synchronizacja ról systemowych nie powiodła się.")]
    private partial void LogFailed(Exception ex);
}
