using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Biuro;

public readonly record struct BiuroId(Guid Value) : IStronglyTypedId;

public readonly record struct CzlonekBiuraId(Guid Value) : IStronglyTypedId;

public readonly record struct GrupaBiuraId(Guid Value) : IStronglyTypedId;

public readonly record struct PowiazanieId(Guid Value) : IStronglyTypedId;

public readonly record struct DostepKlientaId(Guid Value) : IStronglyTypedId;

public readonly record struct ZaproszenieBiuraId(Guid Value) : IStronglyTypedId;

/// <summary>Rola w biurze (ADR-063): zakres uprawnień biura wynika z roli, dostęp do firm klientów z macierzy dostępu.</summary>
public enum RolaBiura
{
    Wlasciciel = 1,
    Operator = 2,
    Asystent = 3,
}

public enum StatusCzlonkaBiura
{
    Aktywny = 1,
    Zawieszony = 2,
}

public enum StatusBiura
{
    Aktywne = 1,
    Zawieszone = 2,
}

/// <summary>Stan powiązania biuro–klient. Aktywne dopiero po zgodzie obu stron i bez odwołania.</summary>
public enum StatusPowiazania
{
    /// <summary>Biuro poprosiło o dostęp; czeka na zgodę właściciela firmy.</summary>
    Zadane = 1,

    /// <summary>Właściciel firmy zaprosił biuro; czeka na akceptację biura.</summary>
    ZaproszoneBiuro = 2,

    Aktywne = 3,

    Odwolane = 4,
}

public enum StronaPowiazania
{
    Biuro = 1,
    Klient = 2,
}

public enum TypPodmiotuDostepu
{
    Grupa = 1,
    Osoba = 2,
}

public enum StatusZaproszeniaBiura
{
    Oczekujace = 1,
    Zaakceptowane = 2,
    Anulowane = 3,
}
