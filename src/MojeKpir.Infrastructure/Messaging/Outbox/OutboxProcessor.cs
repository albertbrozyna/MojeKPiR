using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace MojeKpir.Infrastructure.Messaging.Outbox;

/// <summary>Pętla w tle wywołująca <see cref="OutboxRunner"/>.</summary>
internal sealed class OutboxProcessor(OutboxRunner runner, IOptions<OutboxOptions> options, TimeProvider time) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            int handled;
            try
            {
                handled = await runner.RunOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
#pragma warning disable CA1031 // pętla tła nie może się zakończyć błędem; szczegóły loguje OutboxRunner
            catch (Exception)
#pragma warning restore CA1031
            {
                handled = 0;
            }

            if (handled == 0)
            {
                await Task.Delay(options.Value.PollInterval, time, stoppingToken).ConfigureAwait(false);
            }
        }
    }
}
