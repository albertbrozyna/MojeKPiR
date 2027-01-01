using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Vat;

public readonly record struct WplataVatId(Guid Value) : IStronglyTypedId;

[EventContract("vat.payment-registered", 1)]
public sealed record WplataVatZarejestrowana(Guid TenantId, Guid WplataId, string Okres, DateOnly Data, decimal Kwota) : IDomainEvent;

/// <summary>Wpłata VAT do urzędu za okres rozliczenia (miesiąc albo kwartał). Nie zmienia się: pomyłkę usuwa się i wpisuje od nowa.</summary>
public sealed class WplataVat : AggregateRoot<WplataVatId>, ITenantOwned
{
    public const int MaksymalnaDlugoscOpisu = 200;
    public const decimal MaksymalnaKwota = 999_999_999.99m;

    private WplataVat()
        : base(new WplataVatId(Guid.AllBitsSet))
    {
    }

    private WplataVat(WplataVatId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public DateOnly Data { get; private set; }

    /// <summary><c>RRRR-MM</c> albo <c>RRRR-Qn</c>.</summary>
    public string Okres { get; private set; } = string.Empty;

    public int Rok { get; private set; }

    public decimal Kwota { get; private set; }

    public string? Opis { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<WplataVat> Utworz(WplataVatId id, TenantId tenantId, DateOnly data, OkresPodatkowy okres, decimal kwota, string? opis, DateOnly dzis, DateTimeOffset teraz)
    {
        var bledy = new Dictionary<string, string[]>();
        if (data > dzis)
        {
            bledy["data"] = ["Data wpłaty nie może być z przyszłości."];
        }

        if (okres.Rodzaj == RodzajOkresu.Rok)
        {
            bledy["okres"] = ["VAT rozlicza się za miesiąc albo kwartał."];
        }

        if (kwota is <= 0m or > MaksymalnaKwota || decimal.Round(kwota, 2) != kwota)
        {
            bledy["kwota"] = ["Podaj kwotę większą od zera, z dokładnością do groszy."];
        }

        if (opis?.Trim().Length > MaksymalnaDlugoscOpisu)
        {
            bledy["opis"] = [$"Najwyżej {MaksymalnaDlugoscOpisu} znaków."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("vat.wplata_niepoprawna", "Dane wpłaty są niepoprawne.", bledy);
        }

        var w = new WplataVat(id)
        {
            TenantId = tenantId, Data = data, Okres = okres.ToString(), Rok = okres.Rok, Kwota = kwota, Opis = string.IsNullOrWhiteSpace(opis) ? null : opis.Trim(), UtworzonoO = teraz,
        };
        w.Raise(new WplataVatZarejestrowana(tenantId.Value, id.Value, w.Okres, data, kwota));
        return w;
    }
}
