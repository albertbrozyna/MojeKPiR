using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Identity;

/// <summary>Identyfikator konta użytkownika (konto to model ASP.NET Identity w Infrastructure).</summary>
public readonly record struct UserId(Guid Value) : IStronglyTypedId;
