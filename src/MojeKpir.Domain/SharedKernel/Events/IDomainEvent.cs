namespace MojeKpir.Domain.SharedKernel.Events;

/// <summary>Marker zdarzenia domenowego. Zdarzenia to <c>sealed record</c> z typami prostymi i bez czasu (czas zapisuje outbox).</summary>
public interface IDomainEvent;
