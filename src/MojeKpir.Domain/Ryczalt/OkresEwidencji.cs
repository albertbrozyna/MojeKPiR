using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ryczalt;

public readonly record struct OkresEwidencjiId(Guid Value) : IStronglyTypedId;

[EventContract("ryczalt.period_closed", 1)]
public sealed record OkresEwidencjiZamkniety(Guid TenantId, int Rok, int Miesiac) : IDomainEvent;

[EventContract("ryczalt.period_reopened", 1)]
public sealed record OkresEwidencjiOtwarty(Guid TenantId, int Rok, int Miesiac, string Uzasadnienie) : IDomainEvent;

/// <summary>Miesiąc ewidencji przychodów; brak rekordu oznacza okres otwarty. W zamkniętym nie zapisuje się niczego (pilnuje tego też baza).</summary>
public sealed class OkresEwidencji : AggregateRoot<OkresEwidencjiId>, ITenantOwned
{
    private OkresEwidencji()
        : base(new OkresEwidencjiId(Guid.AllBitsSet))
    {
    }

    private OkresEwidencji(OkresEwidencjiId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public int Rok { get; private set; }

    public int Miesiac { get; private set; }

    public bool Zamkniety { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    /// <summary>Uzasadnienie ostatniego otwarcia.</summary>
    public string? Uzasadnienie { get; private set; }

    public static OkresEwidencji Utworz(OkresEwidencjiId id, TenantId tenantId, int rok, int miesiac, DateTimeOffset teraz) =>
        new(id) { TenantId = tenantId, Rok = rok, Miesiac = miesiac, ZmienionoO = teraz };

    public Result Zamknij(DateTimeOffset teraz)
    {
        if (Zamkniety)
        {
            return Error.BusinessRule("ryczalt.okres_juz_zamkniety", "Miesiąc ewidencji jest już zamknięty.");
        }

        Zamkniety = true;
        ZmienionoO = teraz;
        Raise(new OkresEwidencjiZamkniety(TenantId.Value, Rok, Miesiac));
        return Result.Success();
    }

    public Result Otworz(string? uzasadnienie, DateTimeOffset teraz)
    {
        if (!Zamkniety)
        {
            return Error.BusinessRule("ryczalt.okres_otwarty", "Miesiąc ewidencji jest otwarty.");
        }

        var tekst = uzasadnienie?.Trim();
        if (tekst is not { Length: >= 5 and <= WpisEwidencji.MaksymalnaDlugoscUzasadnienia })
        {
            return Error.Validation(
                "ryczalt.uzasadnienie", "Uzasadnienie jest wymagane.",
                new Dictionary<string, string[]> { ["uzasadnienie"] = [$"Podaj uzasadnienie (5–{WpisEwidencji.MaksymalnaDlugoscUzasadnienia} znaków)."] });
        }

        Zamkniety = false;
        Uzasadnienie = tekst;
        ZmienionoO = teraz;
        Raise(new OkresEwidencjiOtwarty(TenantId.Value, Rok, Miesiac, tekst));
        return Result.Success();
    }
}
