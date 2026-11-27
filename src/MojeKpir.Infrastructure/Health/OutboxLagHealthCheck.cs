using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MojeKpir.Infrastructure.Messaging.Outbox;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Health;

/// <summary>Degraded, gdy najstarsza nieprzetworzona wiadomość przekracza próg wieku.</summary>
internal sealed class OutboxLagHealthCheck(AppDbContext db, TimeProvider time) : IHealthCheck
{
    public static readonly TimeSpan Threshold = TimeSpan.FromMinutes(5);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var oldest = await db.Set<OutboxMessage>()
            .Where(m => m.ProcessedAt == null && m.DeadLetteredAt == null)
            .OrderBy(m => m.OccurredAt)
            .Select(m => (DateTimeOffset?)m.OccurredAt)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        if (oldest is null)
        {
            return HealthCheckResult.Healthy();
        }

        var age = time.GetUtcNow() - oldest.Value;
        return age > Threshold
            ? HealthCheckResult.Degraded($"Najstarsza wiadomość outbox czeka {age.TotalMinutes:F0} min.")
            : HealthCheckResult.Healthy();
    }
}
