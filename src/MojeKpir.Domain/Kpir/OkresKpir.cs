using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kpir;

public readonly record struct OkresKpirId(Guid Value) : IStronglyTypedId;

[EventContract("kpir.period_closed", 1)]
public sealed record OkresKpirZamkniety(Guid TenantId, int Rok, int Miesiac) : IDomainEvent;

[EventContract("kpir.period_locked", 1)]
public sealed record OkresKpirZablokowany(Guid TenantId, int Rok, int Miesiac) : IDomainEvent;

[EventContract("kpir.period_reopened", 1)]
public sealed record OkresKpirOdblokowany(Guid TenantId, int Rok, int Miesiac, string Uzasadnienie, bool ZZablokowanego) : IDomainEvent;

/// <summary>Brak wiersza okresu = okres otwarty.</summary>
public enum StatusOkresuKpir
{
    Otwarty = 0,
    Zamkniety = 1,

    /// <summary>Blokada twarda (np. po złożeniu deklaracji lub wysłaniu JPK) — odblokowanie tylko przez właściciela z uzasadnieniem.</summary>
    Zablokowany = 2,
}

/// <summary>
/// Miesiąc księgi (ADR-031). W okresie innym niż otwarty nie tworzy się, nie zmienia ani nie księguje zapisów; zamknięcie jest odwracalne
/// (odblokowanie z uzasadnieniem i audytem), blokada — tylko przez właściciela.
/// </summary>
public sealed class OkresKpir : AggregateRoot<OkresKpirId>, ITenantOwned
{
    private OkresKpir()
        : base(new OkresKpirId(Guid.AllBitsSet))
    {
    }

    private OkresKpir(OkresKpirId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public int Rok { get; private set; }

    public int Miesiac { get; private set; }

    public StatusOkresuKpir Status { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    /// <summary>Uzasadnienie ostatniego odblokowania.</summary>
    public string? Uzasadnienie { get; private set; }

    public DateOnly Poczatek => new(Rok, Miesiac, 1);

    public DateOnly Koniec => Poczatek.AddMonths(1).AddDays(-1);

    public static Result<OkresKpir> Utworz(OkresKpirId id, TenantId tenantId, int rok, int miesiac, DateTimeOffset teraz) =>
        rok is < 2000 or > 2200 || miesiac is < 1 or > 12
            ? Error.Validation("kpir.okres", "Niepoprawny okres księgi (rok 2000–2200, miesiąc 1–12).")
            : new OkresKpir(id) { TenantId = tenantId, Rok = rok, Miesiac = miesiac, Status = StatusOkresuKpir.Otwarty, ZmienionoO = teraz };

    public Result Zamknij(DateTimeOffset teraz)
    {
        if (Status != StatusOkresuKpir.Otwarty)
        {
            return Error.BusinessRule("kpir.okres_nie_otwarty", "Okres nie jest otwarty.");
        }

        Status = StatusOkresuKpir.Zamkniety;
        ZmienionoO = teraz;
        Raise(new OkresKpirZamkniety(TenantId.Value, Rok, Miesiac));
        return Result.Success();
    }

    public Result Zablokuj(DateTimeOffset teraz)
    {
        if (Status != StatusOkresuKpir.Zamkniety)
        {
            return Error.BusinessRule("kpir.okres_nie_zamkniety", "Zablokować można tylko okres zamknięty.");
        }

        Status = StatusOkresuKpir.Zablokowany;
        ZmienionoO = teraz;
        Raise(new OkresKpirZablokowany(TenantId.Value, Rok, Miesiac));
        return Result.Success();
    }

    public Result Odblokuj(string? uzasadnienie, DateTimeOffset teraz)
    {
        if (Status == StatusOkresuKpir.Otwarty)
        {
            return Error.BusinessRule("kpir.okres_otwarty", "Okres jest już otwarty.");
        }

        var tekst = uzasadnienie?.Trim();
        if (string.IsNullOrEmpty(tekst) || tekst.Length is < 5 or > WpisKpir.MaksymalnaDlugoscUzasadnienia)
        {
            return Error.Validation(
                "kpir.uzasadnienie", "Uzasadnienie jest wymagane.",
                new Dictionary<string, string[]> { ["uzasadnienie"] = [$"Podaj uzasadnienie (5–{WpisKpir.MaksymalnaDlugoscUzasadnienia} znaków)."] });
        }

        var zZablokowanego = Status == StatusOkresuKpir.Zablokowany;
        Status = StatusOkresuKpir.Otwarty;
        Uzasadnienie = tekst;
        ZmienionoO = teraz;
        Raise(new OkresKpirOdblokowany(TenantId.Value, Rok, Miesiac, tekst, zZablokowanego));
        return Result.Success();
    }
}
