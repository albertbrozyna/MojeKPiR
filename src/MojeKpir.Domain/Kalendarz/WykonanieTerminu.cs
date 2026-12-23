using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Kalendarz;

public readonly record struct WykonanieTerminuId(Guid Value) : IStronglyTypedId;

/// <summary>Jeden termin kalendarza oznaczony jako wykonany; cofnięcie usuwa wpis.</summary>
public sealed class WykonanieTerminu : AggregateRoot<WykonanieTerminuId>, ITenantOwned
{
    public const int MaksKlucz = 200;

    private WykonanieTerminu()
        : base(new WykonanieTerminuId(Guid.AllBitsSet))
    {
    }

    private WykonanieTerminu(WykonanieTerminuId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Identyfikator wpisu kalendarza, np. <c>vat:2026-11</c>.</summary>
    public string Klucz { get; private set; } = string.Empty;

    public DateTimeOffset WykonanoO { get; private set; }

    public static WykonanieTerminu Utworz(WykonanieTerminuId id, TenantId tenantId, string klucz, DateTimeOffset teraz) => new(id) { TenantId = tenantId, Klucz = klucz, WykonanoO = teraz };
}
