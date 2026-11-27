namespace MojeKpir.Domain.SharedKernel.Primitives;

/// <summary>Encja należąca do tenanta (filtr EF i RLS po <see cref="TenantId"/>).</summary>
public interface ITenantOwned
{
    TenantId TenantId { get; }
}
