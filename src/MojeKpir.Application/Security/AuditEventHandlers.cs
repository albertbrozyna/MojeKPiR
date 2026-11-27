using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Security;

/// <summary>Wykrycie ponownego użycia refresh tokenu trafia do łańcucha audytu instancji (zdarzenia konta nie należą do tenanta).</summary>
internal sealed class RefreshReuseAuditHandler(IAuditLog audit) : IEventHandler<WykrytoPonowneUzycieTokenu>
{
    public Task Handle(WykrytoPonowneUzycieTokenu domainEvent, CancellationToken cancellationToken) =>
        audit.AppendIndependentAsync(
            new AuditRecord(AuditActorType.System, domainEvent.UserId, nameof(WykrytoPonowneUzycieTokenu), "sesja", domainEvent.SesjaId.ToString(), AuditOutcome.Failure, "auth.refresh_reuse_detected", null, null),
            null,
            domainEvent.UserId,
            cancellationToken);
}
