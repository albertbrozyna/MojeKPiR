namespace MojeKpir.Domain.SharedKernel.Primitives;

/// <summary>Znacznik silnie typowanego identyfikatora (wzorzec: <c>readonly record struct XId(Guid Value)</c>).</summary>
public interface IStronglyTypedId
{
    Guid Value { get; }
}
