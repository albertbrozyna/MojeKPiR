using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ksef;

public readonly record struct WyjasnienieRoznicyKsefId(Guid Value) : IStronglyTypedId;

[EventContract("ksef.reconciliation_explained", 1)]
public sealed record RoznicaKsefWyjasniona(Guid TenantId, Guid WyjasnienieId, string Regula, Guid ObiektId) : IDomainEvent;

[EventContract("ksef.reconciliation_reopened", 1)]
public sealed record RoznicaKsefOtwartaPonownie(Guid TenantId, Guid WyjasnienieId, string Regula, Guid ObiektId) : IDomainEvent;

/// <summary>
/// Decyzja człowieka, że różnica między KSeF a programem jest w porządku (ADR-101). Dotyczy konkretnych wartości: <see cref="Odcisk"/> zmienia się razem z danymi różnicy, a wtedy
/// wyjaśnienie przestaje działać i różnica wraca na listę. Wpis jest niezmienny; cofnięcie dopisuje się raz.
/// </summary>
public sealed class WyjasnienieRoznicyKsef : AggregateRoot<WyjasnienieRoznicyKsefId>, ITenantOwned
{
    public const int MaksUzasadnienia = 500;
    public const int MaksReguly = 64;
    public const int DlugoscOdcisku = 64;

    private WyjasnienieRoznicyKsef()
        : base(new WyjasnienieRoznicyKsefId(Guid.AllBitsSet))
    {
    }

    private WyjasnienieRoznicyKsef(WyjasnienieRoznicyKsefId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public SrodowiskoKsef Srodowisko { get; private set; }

    /// <summary>Kod reguły z rejestru różnic.</summary>
    public string Regula { get; private set; } = string.Empty;

    /// <summary>Litera rodzaju obiektu z identyfikatora różnicy.</summary>
    public string Obiekt { get; private set; } = string.Empty;

    public Guid ObiektId { get; private set; }

    /// <summary>Druga strona porównania; <c>null</c>, gdy różnica dotyczy jednego obiektu.</summary>
    public Guid? DrugiId { get; private set; }

    /// <summary>SHA-256 (hex) wartości, które człowiek widział.</summary>
    public string Odcisk { get; private set; } = string.Empty;

    public string Uzasadnienie { get; private set; } = string.Empty;

    public Guid? Kto { get; private set; }

    public DateTimeOffset KiedyO { get; private set; }

    public Guid? CofnalKto { get; private set; }

    public DateTimeOffset? CofnietoO { get; private set; }

    public bool Aktywne => CofnietoO is null;

    public static Result<WyjasnienieRoznicyKsef> Utworz(
        WyjasnienieRoznicyKsefId id, TenantId tenantId, SrodowiskoKsef srodowisko, string regula, string obiekt, Guid obiektId, Guid? drugiId, string odcisk, string? uzasadnienie, Guid? kto,
        DateTimeOffset teraz)
    {
        if (string.IsNullOrWhiteSpace(uzasadnienie) || uzasadnienie.Trim().Length > MaksUzasadnienia)
        {
            return Error.Validation(
                "ksef.roznica_uzasadnienie", "Podaj uzasadnienie (do 500 znaków).", new Dictionary<string, string[]> { ["uzasadnienie"] = ["Podaj uzasadnienie (do 500 znaków)."] });
        }

        var w = new WyjasnienieRoznicyKsef(id)
        {
            TenantId = tenantId, Srodowisko = srodowisko, Regula = regula, Obiekt = obiekt, ObiektId = obiektId, DrugiId = drugiId, Odcisk = odcisk, Uzasadnienie = uzasadnienie.Trim(), Kto = kto,
            KiedyO = teraz,
        };
        w.Raise(new RoznicaKsefWyjasniona(tenantId.Value, id.Value, regula, obiektId));
        return w;
    }

    public Result Cofnij(Guid? kto, DateTimeOffset teraz)
    {
        if (!Aktywne)
        {
            return Error.Conflict("ksef.roznica_nie_wyjasniona", "Ta różnica nie ma wyjaśnienia, które można cofnąć.");
        }

        (CofnalKto, CofnietoO) = (kto, teraz);
        Raise(new RoznicaKsefOtwartaPonownie(TenantId.Value, Id.Value, Regula, ObiektId));
        return Result.Success();
    }
}
