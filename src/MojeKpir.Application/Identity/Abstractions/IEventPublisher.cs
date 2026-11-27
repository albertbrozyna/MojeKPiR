using MojeKpir.Domain.SharedKernel.Events;

namespace MojeKpir.Application.Identity.Abstractions;

/// <summary>Publikacja zdarzenia do outboxa w bieżącej transakcji (dla zdarzeń bez agregatu).</summary>
public interface IEventPublisher
{
    void Publish(IDomainEvent domainEvent);
}
