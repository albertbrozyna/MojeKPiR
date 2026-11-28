using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Firmy;

/// <summary>Okres korzystania z ulgi (np. preferencyjne składki). Warunki i wyliczenia — etap 09a; tu wyłącznie ewidencja okresów.</summary>
public sealed class UlgaFirmy : AggregateRoot<UlgaFirmyId>, ITenantOwned
{
    private UlgaFirmy()
        : base(new UlgaFirmyId(Guid.AllBitsSet))
    {
    }

    private UlgaFirmy(UlgaFirmyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Rodzaj { get; private set; } = string.Empty;

    public DateOnly Od { get; private set; }

    public DateOnly? Do { get; private set; }

    public static Result<UlgaFirmy> Utworz(UlgaFirmyId id, TenantId tenantId, string rodzaj, DateOnly od, DateOnly? doDnia)
    {
        if (doDnia is { } koniec && koniec < od)
        {
            return Error.Validation("firma.ulga_okres", "Data zakończenia nie może być wcześniejsza niż początek.");
        }

        var ulga = new UlgaFirmy(id) { TenantId = tenantId, Rodzaj = rodzaj, Od = od, Do = doDnia };
        ulga.Raise(new UlgaDodana(tenantId.Value, id.Value, rodzaj));
        return ulga;
    }

    /// <summary>Czy okres tej ulgi nachodzi na podany (ten sam rodzaj nie może się nakładać).</summary>
    public bool Nakladasie(DateOnly od, DateOnly? doDnia) =>
        od <= (Do ?? DateOnly.MaxValue) && Od <= (doDnia ?? DateOnly.MaxValue);

    public Result Zakoncz(DateOnly doDnia)
    {
        if (Do is not null)
        {
            return Error.BusinessRule("firma.ulga_zakonczona", "Ulga jest już zakończona.");
        }

        if (doDnia < Od)
        {
            return Error.Validation("firma.ulga_okres", "Data zakończenia nie może być wcześniejsza niż początek.");
        }

        Do = doDnia;
        Raise(new UlgaZakonczona(TenantId.Value, Id.Value));
        return Result.Success();
    }
}
