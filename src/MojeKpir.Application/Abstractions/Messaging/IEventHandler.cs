using MojeKpir.Domain.SharedKernel.Events;

namespace MojeKpir.Application.Abstractions.Messaging;

/// <summary>Konsument zdarzenia domenowego, wywoływany po commicie (przez outbox). Musi być idempotentny.</summary>
public interface IEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task Handle(TEvent domainEvent, CancellationToken cancellationToken);
}
