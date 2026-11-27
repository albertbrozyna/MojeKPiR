using MojeKpir.Domain.SharedKernel.Events;

namespace MojeKpir.Domain.Tenancy;

[EventContract("tenancy.tenant-created", 1)]
public sealed record TenantUtworzony(Guid TenantId, Guid UserId, string Nazwa) : IDomainEvent;

[EventContract("tenancy.membership-changed", 1)]
public sealed record CzlonkostwoZmienione(Guid TenantId, Guid UserId) : IDomainEvent;

[EventContract("tenancy.role-changed", 1)]
public sealed record RolaZmieniona(Guid TenantId, Guid RolaId) : IDomainEvent;
