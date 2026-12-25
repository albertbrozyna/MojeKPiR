using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Ksef;

public readonly record struct FakturaSprzedazyKsefId(Guid Value) : IStronglyTypedId;

/// <summary>
/// Faktura sprzedaży firmy widziana przez KSeF (ADR-101): dane z listy faktur, w których firma jest sprzedawcą. Służy wyłącznie porównaniu z programem — nie tworzy dokumentu,
/// nie zmienia ksiąg i po zapisaniu jest niezmienna, także w bazie.
/// </summary>
public sealed class FakturaSprzedazyKsef : Entity<FakturaSprzedazyKsefId>, ITenantOwned
{
    private FakturaSprzedazyKsef()
        : base(new FakturaSprzedazyKsefId(Guid.AllBitsSet))
    {
    }

    public FakturaSprzedazyKsef(FakturaSprzedazyKsefId id, TenantId tenantId, SrodowiskoKsef srodowisko, MetadaneFakturyKsef m, DateTimeOffset teraz)
        : base(id)
    {
        ArgumentNullException.ThrowIfNull(m);
        (TenantId, Srodowisko, WykrytoO) = (tenantId, srodowisko, teraz);
        (NumerKsef, NumerFaktury, DataWystawienia) = (m.NumerKsef, m.NumerFaktury, m.DataWystawienia);
        (DataNadania, DataZapisu) = (m.DataNadania.ToUniversalTime(), m.DataZapisu.ToUniversalTime());
        SprzedawcaNip = m.SprzedawcaNip;
        NabywcaRodzaj = TekstKsef.Skroc(m.Nabywca?.Rodzaj, NabywcaFakturyKsef.MaksRodzaju) ?? "None";
        NabywcaId = TekstKsef.Skroc(m.Nabywca?.Identyfikator, NabywcaFakturyKsef.MaksIdentyfikatora);
        NabywcaNazwa = TekstKsef.Skroc(m.Nabywca?.Nazwa, MetadaneFakturyKsef.MaksNazwy);
        (Netto, Vat, Brutto, Waluta) = (m.Netto, m.Vat, m.Brutto, m.Waluta);
        (Rodzaj, KodSystemowy, Skrot, Samofakturowanie) = (m.Rodzaj, m.KodSystemowy, m.Skrot, m.Samofakturowanie);
    }

    public TenantId TenantId { get; private set; }

    public SrodowiskoKsef Srodowisko { get; private set; }

    public string NumerKsef { get; private set; } = string.Empty;

    public string NumerFaktury { get; private set; } = string.Empty;

    public DateOnly DataWystawienia { get; private set; }

    public DateTimeOffset DataNadania { get; private set; }

    public DateTimeOffset DataZapisu { get; private set; }

    public string SprzedawcaNip { get; private set; } = string.Empty;

    /// <summary><c>Nip</c>, <c>VatUe</c>, <c>Other</c> albo <c>None</c>.</summary>
    public string NabywcaRodzaj { get; private set; } = string.Empty;

    public string? NabywcaId { get; private set; }

    public string? NabywcaNazwa { get; private set; }

    public decimal Netto { get; private set; }

    /// <summary>Podatek w złotych, także dla faktury w walucie obcej.</summary>
    public decimal Vat { get; private set; }

    public decimal Brutto { get; private set; }

    public string Waluta { get; private set; } = string.Empty;

    public string Rodzaj { get; private set; } = string.Empty;

    public string KodSystemowy { get; private set; } = string.Empty;

    /// <summary>SHA-256 pliku (Base64) — ten sam, który ma archiwum wysyłki, o ile fakturę przesłał program.</summary>
    public string Skrot { get; private set; } = string.Empty;

    /// <summary>Fakturę wystawił nabywca w imieniu firmy — program nie mógł jej znać.</summary>
    public bool Samofakturowanie { get; private set; }

    public DateTimeOffset WykrytoO { get; private set; }
}
