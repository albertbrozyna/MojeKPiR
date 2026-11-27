using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Identity;

public readonly record struct RefreshTokenId(Guid Value) : IStronglyTypedId;
