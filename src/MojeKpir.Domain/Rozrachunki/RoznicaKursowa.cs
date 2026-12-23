using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Rozrachunki;

public readonly record struct RoznicaKursowaId(Guid Value) : IStronglyTypedId;

public enum RodzajRoznicyKursowej
{
    /// <summary>Zwiększa przychody (art. 24c ust. 1 ustawy o PIT).</summary>
    Dodatnia = 1,

    /// <summary>Zwiększa koszty uzyskania przychodów.</summary>
    Ujemna = 2,
}

[EventContract("fx_difference.calculated", 1)]
public sealed record RoznicaKursowaNaliczona(Guid TenantId, Guid RoznicaId, Guid DokumentId, string Rodzaj, decimal Kwota) : IDomainEvent;

/// <summary>Skąd wziął się kurs dnia zapłaty: kurs faktycznie zastosowany podany przez użytkownika albo średni kurs NBP z ostatniego dnia roboczego przed zapłatą (art. 24c ust. 4).</summary>
public sealed record KursZaplaty(decimal Kurs, bool FaktycznieZastosowany, string? TabelaNbp, DateOnly? DataTabeli, decimal? KursNbp)
{
    /// <summary>Kurs zastosowany odbiega od średniego kursu NBP o więcej niż próg — organ podatkowy może zażądać wyjaśnień (art. 24c ust. 5).</summary>
    public bool OdbiegaOd(decimal progProcent) => FaktycznieZastosowany && KursNbp is { } nbp && Math.Abs(Kurs - nbp) > nbp * progProcent / 100m;
}

/// <summary>
/// Dane do wyliczenia. <see cref="Przypisano"/> to część płatności w walucie ze znakiem (plus — zapłata, minus — zwrot), <see cref="Udzial"/> — jaka część kwoty dokumentu jest
/// przychodem albo kosztem (podatek VAT nim nie jest).
/// </summary>
public sealed record DaneRoznicyKursowej(
    PlatnoscId PlatnoscId, RozrachunekId RozrachunekId, Guid DokumentId, string Numer, RodzajRozrachunku Rozrachunek, DateOnly Data, string Waluta, decimal Przypisano, decimal Udzial,
    decimal KursDokumentu, KursZaplaty Kurs, decimal ProgOdchyleniaProcent);

/// <summary>
/// Różnica kursowa od zapłaty dokumentu w walucie obcej (art. 24c ust. 2–3 pkt 1 i 2 ustawy o PIT, ADR-088). Zapis jest niezmienny; cofnięcie zapłaty oznacza go jako cofnięty,
/// a gdy różnica weszła już do księgi — powstaje zapis z kwotą przeciwną.
/// </summary>
public sealed class RoznicaKursowa : AggregateRoot<RoznicaKursowaId>, ITenantOwned
{
    private const int MiejscaUdzialu = 6;

    private RoznicaKursowa()
        : base(new RoznicaKursowaId(Guid.AllBitsSet))
    {
    }

    private RoznicaKursowa(RoznicaKursowaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public PlatnoscId PlatnoscId { get; private set; }

    public RozrachunekId RozrachunekId { get; private set; }

    public Guid DokumentId { get; private set; }

    public string Numer { get; private set; } = string.Empty;

    public DateOnly Data { get; private set; }

    public RodzajRoznicyKursowej Rodzaj { get; private set; }

    public string Waluta { get; private set; } = string.Empty;

    public decimal Przypisano { get; private set; }

    public decimal Udzial { get; private set; }

    /// <summary>Część zapłaty, która jest przychodem albo kosztem, w walucie i ze znakiem przypisania.</summary>
    public decimal KwotaWaluty { get; private set; }

    public decimal KursDokumentu { get; private set; }

    public decimal KursZaplaty { get; private set; }

    public bool KursFaktyczny { get; private set; }

    public string? TabelaNbp { get; private set; }

    public DateOnly? DataTabeli { get; private set; }

    public bool KursDoWyjasnienia { get; private set; }

    /// <summary>Kwota w złotych do kolumny przychodów (różnica dodatnia) albo kosztów (ujemna); poniżej zera tylko w zapisie cofającym.</summary>
    public decimal Kwota { get; private set; }

    /// <summary>Różnica, którą ten zapis odwraca.</summary>
    public Guid? CofaId { get; private set; }

    public bool Cofnieta { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static RoznicaKursowa Nalicz(RoznicaKursowaId id, TenantId tenantId, DaneRoznicyKursowej dane, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var udzial = decimal.Round(Math.Clamp(dane.Udzial, 0m, 1m), MiejscaUdzialu, MidpointRounding.AwayFromZero);
        var waluta = decimal.Round(dane.Przypisano * udzial, 2, MidpointRounding.AwayFromZero);
        var wDniuZaplaty = NaZlote(waluta, dane.Kurs.Kurs);
        var wDokumencie = NaZlote(waluta, dane.KursDokumentu);

        // Należność: zysk, gdy waluta przyszła droższa niż w przychodzie. Zobowiązanie: zysk, gdy zapłacono mniej złotych, niż wynosił koszt.
        var zysk = dane.Rozrachunek == RodzajRozrachunku.Naleznosc ? wDniuZaplaty - wDokumencie : wDokumencie - wDniuZaplaty;
        var r = new RoznicaKursowa(id)
        {
            TenantId = tenantId, PlatnoscId = dane.PlatnoscId, RozrachunekId = dane.RozrachunekId, DokumentId = dane.DokumentId, Numer = dane.Numer, Data = dane.Data,
            Rodzaj = zysk < 0m ? RodzajRoznicyKursowej.Ujemna : RodzajRoznicyKursowej.Dodatnia, Waluta = dane.Waluta, Przypisano = dane.Przypisano, Udzial = udzial, KwotaWaluty = waluta,
            KursDokumentu = dane.KursDokumentu, KursZaplaty = dane.Kurs.Kurs, KursFaktyczny = dane.Kurs.FaktycznieZastosowany, TabelaNbp = dane.Kurs.TabelaNbp, DataTabeli = dane.Kurs.DataTabeli,
            KursDoWyjasnienia = dane.Kurs.OdbiegaOd(dane.ProgOdchyleniaProcent), Kwota = Math.Abs(zysk), UtworzonoO = teraz,
        };
        if (r.Kwota != 0m)
        {
            r.Raise(new RoznicaKursowaNaliczona(tenantId.Value, id.Value, r.DokumentId, r.Rodzaj.ToString(), r.Kwota));
        }

        return r;
    }

    public void OznaczCofnieta() => Cofnieta = true;

    /// <summary>Zapis z kwotą przeciwną dla różnicy, która jest już w księdze.</summary>
    public RoznicaKursowa Odwroc(RoznicaKursowaId id, DateTimeOffset teraz)
    {
        OznaczCofnieta();
        return new RoznicaKursowa(id)
        {
            TenantId = TenantId, PlatnoscId = PlatnoscId, RozrachunekId = RozrachunekId, DokumentId = DokumentId, Numer = Numer, Data = Data, Rodzaj = Rodzaj, Waluta = Waluta,
            Przypisano = -Przypisano, Udzial = Udzial, KwotaWaluty = -KwotaWaluty, KursDokumentu = KursDokumentu, KursZaplaty = KursZaplaty, KursFaktyczny = KursFaktyczny,
            TabelaNbp = TabelaNbp, DataTabeli = DataTabeli, Kwota = -Kwota, CofaId = Id.Value, UtworzonoO = teraz,
        };
    }

    private static decimal NaZlote(decimal kwota, decimal kurs) => decimal.Round(kwota * kurs, 2, MidpointRounding.AwayFromZero);
}
