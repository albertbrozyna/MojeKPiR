using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Dokumenty;

public readonly record struct WysylkaFakturyId(Guid Value) : IStronglyTypedId;

[EventContract("faktura.email_requested", 1)]
public sealed record WysylkaFakturyZlecona(Guid TenantId, Guid WysylkaId, Guid FakturaId) : IDomainEvent;

public enum StatusWysylki
{
    Oczekuje = 1,
    Wyslana = 2,
    Nieudana = 3,
}

/// <summary>Wysyłka faktury na jeden adres (kilku odbiorców = kilka wysyłek, więc ponowienie nie dubluje maila u pozostałych).</summary>
public sealed class WysylkaFaktury : AggregateRoot<WysylkaFakturyId>, ITenantOwned
{
    public const int MaksymalnaDlugoscAdresu = 254;
    public const int MaksymalnaDlugoscTematu = 200;
    public const int MaksymalnaDlugoscTresci = 4000;

    private WysylkaFaktury()
        : base(new WysylkaFakturyId(Guid.AllBitsSet))
    {
    }

    private WysylkaFaktury(WysylkaFakturyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public Guid FakturaId { get; private set; }

    public string Adres { get; private set; } = string.Empty;

    public string Temat { get; private set; } = string.Empty;

    public string Tresc { get; private set; } = string.Empty;

    /// <summary>Język wydruku w załączniku.</summary>
    public string Jezyk { get; private set; } = string.Empty;

    public StatusWysylki Status { get; private set; }

    public DateTimeOffset ZleconoO { get; private set; }

    public DateTimeOffset? ZakonczonoO { get; private set; }

    /// <summary>Kod przyczyny niepowodzenia (tłumaczenie), bez szczegółów serwera pocztowego.</summary>
    public string? KodBledu { get; private set; }

    public static Result<WysylkaFaktury> Zlec(
        WysylkaFakturyId id, TenantId tenantId, Faktura faktura, string adres, string temat, string tresc, string jezyk, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(faktura);
        ArgumentNullException.ThrowIfNull(temat);
        if (faktura.Status != StatusFaktury.Wystawiona)
        {
            return Error.BusinessRule("faktura.wysylka_szkicu", "Szkicu nie można wysłać — najpierw wystaw fakturę.");
        }

        if (temat.Any(char.IsControl))
        {
            return Error.Validation("faktura.wysylka_temat", "Temat nie może zawierać znaków sterujących.", new Dictionary<string, string[]> { ["temat"] = ["Temat musi być jednym wierszem."] });
        }

        var w = new WysylkaFaktury(id)
        {
            TenantId = tenantId, FakturaId = faktura.Id.Value, Adres = adres, Temat = temat, Tresc = tresc, Jezyk = jezyk, Status = StatusWysylki.Oczekuje, ZleconoO = teraz,
        };
        w.Raise(new WysylkaFakturyZlecona(tenantId.Value, id.Value, faktura.Id.Value));
        return w;
    }

    public void OznaczWyslana(DateTimeOffset teraz) => Zakoncz(StatusWysylki.Wyslana, null, teraz);

    public void OznaczNieudana(string kod, DateTimeOffset teraz) => Zakoncz(StatusWysylki.Nieudana, kod, teraz);

    private void Zakoncz(StatusWysylki status, string? kod, DateTimeOffset teraz)
    {
        if (Status == StatusWysylki.Oczekuje)
        {
            (Status, KodBledu, ZakonczonoO) = (status, kod, teraz);
        }
    }
}
