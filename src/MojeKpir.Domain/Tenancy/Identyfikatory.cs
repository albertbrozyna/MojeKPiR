using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Tenancy;

public readonly record struct CzlonkostwoId(Guid Value) : IStronglyTypedId;

public readonly record struct RolaId(Guid Value) : IStronglyTypedId;

public readonly record struct ZaproszenieId(Guid Value) : IStronglyTypedId;

public enum StatusTenanta
{
    Aktywny = 1,
    Zawieszony = 2,
    DoUsuniecia = 3,
    Usuniety = 4,
}

public enum StatusCzlonkostwa
{
    Aktywne = 1,
    Zawieszone = 2,
}

public enum StatusZaproszenia
{
    Oczekujace = 1,
    Zaakceptowane = 2,
    Anulowane = 3,
    Odrzucone = 4,
}
