using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Messaging;
using MojeKpir.Infrastructure.Messaging.Outbox;

namespace MojeKpir.Infrastructure.Persistence.Interceptors;

/// <summary>W <c>SavingChanges</c> zamienia zdarzenia agregatów na wiersze outboxa w tej samej transakcji.</summary>
internal sealed class DomainEventsToOutboxInterceptor(EventSerializer serializer, TimeProvider time, IIdGenerator ids) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Collect(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var aggregates = context.ChangeTracker.Entries<IAggregateRoot>()
            .Select(e => e.Entity)
            .Where(a => a.DomainEvents.Count > 0)
            .ToList();

        var now = time.GetUtcNow();
        foreach (var aggregate in aggregates)
        {
            var tenant = aggregate is ITenantOwned owned ? owned.TenantId.Value : (Guid?)null;
            foreach (var domainEvent in aggregate.DomainEvents)
            {
                var (name, payload) = serializer.Serialize(domainEvent);
                context.Set<OutboxMessage>().Add(new OutboxMessage
                {
                    Id = ids.NewId(),
                    EventType = name,
                    Payload = payload,
                    TenantId = tenant,
                    OccurredAt = now,
                    NextAttemptAt = now,
                });
            }

            aggregate.ClearDomainEvents();
        }
    }
}
