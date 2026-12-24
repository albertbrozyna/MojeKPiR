using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Ksef;

public readonly record struct SesjaKsefId(Guid Value) : IStronglyTypedId;

public enum StatusSesjiKsef
{
    Otwarta = 1,

    /// <summary>Zamknięta przez program; KSeF kończy przetwarzanie.</summary>
    Zamknieta = 2,
    Przetworzona = 3,

    /// <summary>Anulowana przez KSeF albo zakończona bez poprawnych faktur.</summary>
    Nieudana = 4,
}

/// <summary>Sesja interaktywna KSeF — w niej program przesyła faktury i po niej rozpoznaje, co KSeF naprawdę otrzymał.</summary>
public sealed class SesjaKsef : AggregateRoot<SesjaKsefId>, ITenantOwned
{
    private SesjaKsef()
        : base(new SesjaKsefId(Guid.AllBitsSet))
    {
    }

    private SesjaKsef(SesjaKsefId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public SrodowiskoKsef Srodowisko { get; private set; }

    /// <summary>Numer referencyjny nadany przez KSeF.</summary>
    public string Referencja { get; private set; } = string.Empty;

    public StatusSesjiKsef Status { get; private set; }

    public int? KodStatusu { get; private set; }

    public string? OpisStatusu { get; private set; }

    public DateTimeOffset OtwartaO { get; private set; }

    public DateTimeOffset WaznaDo { get; private set; }

    public DateTimeOffset? ZamknietaO { get; private set; }

    /// <summary>Po tym stanie KSeF nie przyjmie już do sesji żadnej faktury.</summary>
    public bool Zakonczona => Status is StatusSesjiKsef.Przetworzona or StatusSesjiKsef.Nieudana;

    public static SesjaKsef Otworz(SesjaKsefId id, TenantId tenantId, SrodowiskoKsef srodowisko, string referencja, DateTimeOffset waznaDo, DateTimeOffset teraz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(referencja);
        return new SesjaKsef(id) { TenantId = tenantId, Srodowisko = srodowisko, Referencja = referencja, Status = StatusSesjiKsef.Otwarta, OtwartaO = teraz, WaznaDo = waznaDo };
    }

    public void Zamknij(DateTimeOffset teraz)
    {
        if (Status == StatusSesjiKsef.Otwarta)
        {
            (Status, ZamknietaO) = (StatusSesjiKsef.Zamknieta, teraz);
        }
    }

    /// <summary>
    /// Stan zwrócony przez KSeF. Kody sesji interaktywnej wg OpenAPI KSeF 2.0: 100 otwarta, 170 zamknięta (trwa przetwarzanie), 200 przetworzona, pozostałe — błąd.
    /// </summary>
    public void ZapiszStatus(int kod, string? opis, DateTimeOffset teraz)
    {
        (KodStatusu, OpisStatusu) = (kod, TekstKsef.Skroc(opis, PolaczenieKsef.MaksOpisuBledu));
        Status = kod switch
        {
            100 => Status,
            170 => StatusSesjiKsef.Zamknieta,
            200 => StatusSesjiKsef.Przetworzona,
            _ => StatusSesjiKsef.Nieudana,
        };
        if (Status != StatusSesjiKsef.Otwarta)
        {
            ZamknietaO ??= teraz;
        }
    }
}
