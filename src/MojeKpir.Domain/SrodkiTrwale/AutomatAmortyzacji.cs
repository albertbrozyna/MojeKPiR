using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.SrodkiTrwale;

public readonly record struct AutomatAmortyzacjiId(Guid Value) : IStronglyTypedId;

/// <summary>Zgoda firmy na comiesięczne naliczanie odpisów bez udziału człowieka. Działa w imieniu osoby, która ją włączyła — gdy ta straci uprawnienie, automat staje.</summary>
public sealed class AutomatAmortyzacji : AggregateRoot<AutomatAmortyzacjiId>, ITenantOwned
{
    private AutomatAmortyzacji()
        : base(new AutomatAmortyzacjiId(Guid.AllBitsSet))
    {
    }

    private AutomatAmortyzacji(AutomatAmortyzacjiId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public bool Wlaczony { get; private set; }

    public Guid? ZmienilId { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    public static AutomatAmortyzacji Utworz(AutomatAmortyzacjiId id, TenantId tenantId) => new(id) { TenantId = tenantId };

    public void Ustaw(bool wlaczony, Guid? uzytkownik, DateTimeOffset teraz) => (Wlaczony, ZmienilId, ZmienionoO) = (wlaczony, uzytkownik, teraz);
}
