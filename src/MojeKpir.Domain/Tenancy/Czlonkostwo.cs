using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Tenancy;

/// <summary>Członkostwo użytkownika w tenancie wraz z przypisanymi rolami (zbiór <see cref="RolaId"/>).</summary>
public sealed class Czlonkostwo : AggregateRoot<CzlonkostwoId>, ITenantOwned
{
    private List<Guid> _role = [];

    private Czlonkostwo()
        : base(new CzlonkostwoId(Guid.AllBitsSet))
    {
    }

    private Czlonkostwo(CzlonkostwoId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public UserId UserId { get; private set; }

    public StatusCzlonkostwa Status { get; private set; }

    public DateTimeOffset DolaczonoO { get; private set; }

    public IReadOnlyCollection<Guid> Role => _role.AsReadOnly();

    public bool JestAktywne => Status == StatusCzlonkostwa.Aktywne;

    public static Czlonkostwo Utworz(CzlonkostwoId id, TenantId tenantId, UserId userId, RolaId rola, DateTimeOffset teraz)
    {
        var czlonkostwo = new Czlonkostwo(id)
        {
            TenantId = tenantId,
            UserId = userId,
            Status = StatusCzlonkostwa.Aktywne,
            DolaczonoO = teraz,
            _role = [rola.Value],
        };
        czlonkostwo.Raise(new CzlonkostwoZmienione(tenantId.Value, userId.Value));
        return czlonkostwo;
    }

    public bool MaRole(RolaId rola) => _role.Contains(rola.Value);

    public Result DodajRole(RolaId rola)
    {
        if (MaRole(rola))
        {
            return Error.Conflict("czlonkostwo.rola_juz_przypisana", "Członek ma już tę rolę.");
        }

        _role.Add(rola.Value);
        Raise(new CzlonkostwoZmienione(TenantId.Value, UserId.Value));
        return Result.Success();
    }

    public Result OdbierzRole(RolaId rola)
    {
        if (!_role.Remove(rola.Value))
        {
            return Error.NotFound("czlonkostwo.rola_nie_przypisana", "Członek nie ma tej roli.");
        }

        Raise(new CzlonkostwoZmienione(TenantId.Value, UserId.Value));
        return Result.Success();
    }

    /// <summary>Zamienia wszystkie role (zmiana roli członka).</summary>
    public void UstawRole(IEnumerable<RolaId> role)
    {
        ArgumentNullException.ThrowIfNull(role);
        _role = [.. role.Select(r => r.Value).Distinct()];
        Raise(new CzlonkostwoZmienione(TenantId.Value, UserId.Value));
    }

    public void Zawies()
    {
        Status = StatusCzlonkostwa.Zawieszone;
        Raise(new CzlonkostwoZmienione(TenantId.Value, UserId.Value));
    }

    public void Przywroc()
    {
        Status = StatusCzlonkostwa.Aktywne;
        Raise(new CzlonkostwoZmienione(TenantId.Value, UserId.Value));
    }

    /// <summary>Zdarzenie dla członkostwa usuwanego z bazy (cache uprawnień).</summary>
    public void OznaczUsuniete() => Raise(new CzlonkostwoZmienione(TenantId.Value, UserId.Value));
}
