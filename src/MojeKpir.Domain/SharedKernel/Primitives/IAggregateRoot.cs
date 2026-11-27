using MojeKpir.Domain.SharedKernel.Events;

namespace MojeKpir.Domain.SharedKernel.Primitives;

public interface IAggregateRoot
{
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }

    void ClearDomainEvents();
}
