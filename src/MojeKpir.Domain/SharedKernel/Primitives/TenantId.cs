namespace MojeKpir.Domain.SharedKernel.Primitives;

public readonly record struct TenantId(Guid Value) : IStronglyTypedId;
