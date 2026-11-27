using Microsoft.EntityFrameworkCore;
using MojeKpir.Application.Admin;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Messaging.Outbox;

internal sealed class OutboxAdmin(AppDbContext db, TimeProvider time) : IOutboxAdmin
{
    public async Task<IReadOnlyList<DeadLetterDto>> ListDeadLettersAsync(int limit, CancellationToken cancellationToken) =>
        await db.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.DeadLetteredAt != null)
            .OrderByDescending(m => m.DeadLetteredAt)
            .Take(limit)
            .Select(m => new DeadLetterDto(m.Id, m.EventType, m.OccurredAt, m.Attempts, m.DeadLetteredAt, m.LastError))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> RequeueAsync(Guid id, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var updated = await db.Set<OutboxMessage>()
            .Where(m => m.Id == id && m.DeadLetteredAt != null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.DeadLetteredAt, (DateTimeOffset?)null)
                .SetProperty(m => m.Attempts, 0)
                .SetProperty(m => m.NextAttemptAt, now)
                .SetProperty(m => m.LastError, (string?)null), cancellationToken).ConfigureAwait(false);
        return updated > 0;
    }
}
