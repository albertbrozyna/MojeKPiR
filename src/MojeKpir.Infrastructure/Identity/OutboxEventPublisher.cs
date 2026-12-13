using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Infrastructure.Messaging;
using MojeKpir.Infrastructure.Messaging.Outbox;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Identity;

/// <summary>Zdarzenie bez agregatu trafia do outboxa w tej samej transakcji co reszta zmian żądania.</summary>
internal sealed class OutboxEventPublisher(AppDbContext db, EventSerializer serializer, TimeProvider time, IIdGenerator ids, ICurrentLanguage language) : IEventPublisher
{
    public void Publish(IDomainEvent domainEvent)
    {
        // E-mail zlecony w żądaniu dziedziczy język tego żądania (ADR-064), o ile zdarzenie nie niesie jawnego języka odbiorcy.
        if (domainEvent is ZazadanoWyslaniaEmaila { Jezyk: null } email)
        {
            domainEvent = email with { Jezyk = language.Code };
        }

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
