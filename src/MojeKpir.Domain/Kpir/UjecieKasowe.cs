using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Kpir;

public readonly record struct UjecieKasoweId(Guid Value) : IStronglyTypedId;

/// <summary>Koszt w kolumnie wzoru księgi.</summary>
public sealed record KosztUjecia(string Pole, decimal Kwota);

/// <summary>Przychód albo koszt dokumentu, który przypada na zapłaconą dotąd część.</summary>
public sealed record CzescDokumentu(decimal Przychod, IReadOnlyList<KosztUjecia> Koszty)
{
    public static readonly CzescDokumentu Zero = new(0m, []);

    public bool Pusta => Przychod == 0m && Koszty.All(k => k.Kwota == 0m);

    /// <summary>Część dla <paramref name="zaplacono"/> z <paramref name="brutto"/>; cała kwota przy pełnej zapłacie, więc grosze z zaokrągleń nie giną.</summary>
    public CzescDokumentu Dla(decimal zaplacono, decimal brutto)
    {
        decimal Udzial(decimal kwota) => brutto == 0m ? 0m : decimal.Round(kwota * zaplacono / brutto, 2, MidpointRounding.AwayFromZero);
        return new(Udzial(Przychod), [.. Koszty.Select(k => k with { Kwota = Udzial(k.Kwota) })]);
    }

    public CzescDokumentu Minus(CzescDokumentu inna)
    {
        ArgumentNullException.ThrowIfNull(inna);
        var pola = Koszty.Select(k => k.Pole).Union(inna.Koszty.Select(k => k.Pole), StringComparer.Ordinal).Order(StringComparer.Ordinal);
        decimal Kwota(CzescDokumentu c, string pole) => c.Koszty.Where(k => k.Pole == pole).Sum(k => k.Kwota);
        return new(Przychod - inna.Przychod, [.. pola.Select(p => new KosztUjecia(p, Kwota(this, p) - Kwota(inna, p))).Where(k => k.Kwota != 0m)]);
    }

    public CzescDokumentu Plus(CzescDokumentu inna)
    {
        ArgumentNullException.ThrowIfNull(inna);
        return Minus(Zero.Minus(inna));
    }
}

/// <summary>
/// Przychód albo koszt ujęty w dniu zapłaty przy metodzie kasowej (art. 14c ust. 2 i art. 22 ust. 4a ustawy o PIT, ADR-122). Zapis jest niezmienny; cofnięcie zapłaty
/// oznacza go jako cofnięty, a gdy wszedł już do księgi — powstaje zapis z kwotą przeciwną.
/// </summary>
public sealed class UjecieKasowe : AggregateRoot<UjecieKasoweId>, ITenantOwned
{
    private List<KosztUjecia> _koszty = [];

    private UjecieKasowe()
        : base(new UjecieKasoweId(Guid.AllBitsSet))
    {
    }

    private UjecieKasowe(UjecieKasoweId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public Guid DokumentId { get; private set; }

    public RozrachunekId RozrachunekId { get; private set; }

    /// <summary><c>null</c>, gdy przychód powstał bez zapłaty — po upływie okresu od wystawienia faktury (art. 14c ust. 2 pkt 1).</summary>
    public PlatnoscId? PlatnoscId { get; private set; }

    public RodzajRozrachunku Rodzaj { get; private set; }

    public string Numer { get; private set; } = string.Empty;

    /// <summary>Dzień przychodu albo potrącenia kosztu.</summary>
    public DateOnly Data { get; private set; }

    /// <summary>Część zapłaty ze znakiem: plus — zapłata, minus — zwrot.</summary>
    public decimal Przypisano { get; private set; }

    public decimal Przychod { get; private set; }

    /// <summary>Średni kurs NBP z dnia roboczego przed dniem przychodu (art. 11a ust. 1 ustawy o PIT); <c>null</c> dla złotych i dla kosztu, który ma kurs dokumentu.</summary>
    public decimal? Kurs { get; private set; }

    public string? TabelaNbp { get; private set; }

    public IReadOnlyList<KosztUjecia> Koszty => _koszty;

    public Guid? CofaId { get; private set; }

    public bool Cofniete { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public CzescDokumentu Czesc => new(Przychod, _koszty);

    public static UjecieKasowe Utworz(UjecieKasoweId id, Rozrachunek rozrachunek, PlatnoscId? platnosc, DateOnly data, decimal przypisano, CzescDokumentu czesc, DateTimeOffset teraz,
        (decimal Kurs, string Tabela)? kurs = null)
    {
        ArgumentNullException.ThrowIfNull(rozrachunek);
        ArgumentNullException.ThrowIfNull(czesc);
        return new(id)
        {
            TenantId = rozrachunek.TenantId, DokumentId = rozrachunek.DokumentId!.Value, RozrachunekId = rozrachunek.Id, PlatnoscId = platnosc, Rodzaj = rozrachunek.Rodzaj,
            Numer = rozrachunek.Numer, Data = data, Przypisano = przypisano, Przychod = czesc.Przychod, _koszty = [.. czesc.Koszty], Kurs = kurs?.Kurs, TabelaNbp = kurs?.Tabela,
            UtworzonoO = teraz,
        };
    }

    public void OznaczCofniete() => Cofniete = true;

    /// <summary>Zapis z kwotą przeciwną dla ujęcia, które jest już w księdze.</summary>
    public UjecieKasowe Odwroc(UjecieKasoweId id, DateTimeOffset teraz)
    {
        OznaczCofniete();
        var przeciwna = CzescDokumentu.Zero.Minus(Czesc);
        return new(id)
        {
            TenantId = TenantId, DokumentId = DokumentId, RozrachunekId = RozrachunekId, PlatnoscId = PlatnoscId, Rodzaj = Rodzaj, Numer = Numer, Data = Data, Przypisano = -Przypisano,
            Przychod = przeciwna.Przychod, _koszty = [.. przeciwna.Koszty], Kurs = Kurs, TabelaNbp = TabelaNbp, CofaId = Id.Value, UtworzonoO = teraz,
        };
    }
}
