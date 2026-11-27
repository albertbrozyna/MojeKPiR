using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Infrastructure.Messaging;
using MojeKpir.Infrastructure.Messaging.Outbox;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Identity;

/// <summary>Zdarzenie bez agregatu trafia do outboxa w tej samej transakcji co reszta zmian żądania.</summary>
internal sealed class OutboxEventPublisher(AppDbContext db, EventSerializer serializer, TimeProvider time, IIdGenerator ids) : IEventPublisher
{
    public void Publish(IDomainEvent domainEvent)
    {
        var (name, payload) = serializer.Serialize(domainEvent);
        var now = time.GetUtcNow();
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = ids.NewId(),
            EventType = name,
            Payload = payload,
            OccurredAt = now,
            NextAttemptAt = now,
        });
    }
}
