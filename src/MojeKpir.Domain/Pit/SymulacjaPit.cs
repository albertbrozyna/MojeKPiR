using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Domain.Pit;

/// <summary>Stawka ryczałtu; powyżej <paramref name="Prog"/> przychodu rocznego obowiązuje <paramref name="StopaPowyzej"/>.</summary>
public sealed record StawkaRyczaltu(string Kod, decimal Stopa, decimal? Prog = null, decimal? StopaPowyzej = null)
{
    public decimal Podatek(decimal podstawa) =>
        Prog is { } prog && StopaPowyzej is { } powyzej && podstawa > prog ? (prog * Stopa / 100m) + ((podstawa - prog) * powyzej / 100m) : podstawa * Stopa / 100m;
}

/// <summary>Ryczałt od przychodów ewidencjonowanych (<c>pit.ryczalt</c>); <paramref name="LimitPrzychodu"/> dotyczy przychodu z poprzedniego roku.</summary>
public sealed record RyczaltPit(IReadOnlyList<StawkaRyczaltu> Stawki, decimal OdliczanaCzescZdrowotnejProc, decimal LimitPrzychodu);

/// <summary>Udział stawki w przychodzie, w procentach; udziały sumują się do 100.</summary>
public sealed record UdzialStawki(string Kod, decimal Procent);

/// <summary>Założenia roczne. Koszty nie obejmują składek ZUS; odliczenia od dochodu są takie same dla każdej formy.</summary>
public sealed record DaneSymulacjiPit(
    decimal Przychod, decimal Koszty, decimal SkladkiSpoleczne, decimal Fundusze, int MiesiaceUbezpieczenia, decimal Straty, decimal OdliczeniaOdDochodu, decimal OdliczeniaOdPodatku,
    IReadOnlyList<UdzialStawki> StawkiRyczaltu);

public sealed record ZasadySymulacjiPit(ZasadyPit Pit, RyczaltPit Ryczalt, ZasadyZdrowotnej Zdrowotna);

/// <summary>Wynik formy; <see cref="Obciazenie"/> to podatek i wszystkie składki, <see cref="DoDyspozycji"/> — przychód po kosztach i obciążeniach.</summary>
public sealed record WynikFormyPit(
    string Forma, decimal SkladkaZdrowotna, decimal OdliczonaZdrowotna, decimal Podstawa, decimal Podatek, decimal Obciazenie, decimal DoDyspozycji, IReadOnlyList<string> Ostrzezenia)
{
    internal static WynikFormyPit Z(string forma, DaneSymulacjiPit d, decimal zdrowotna, decimal odliczona, decimal podstawa, decimal podatek, IReadOnlyList<string> ostrzezenia)
    {
        var obciazenie = podatek + d.SkladkiSpoleczne + d.Fundusze + zdrowotna;
        return new(forma, zdrowotna, odliczona, podstawa, podatek, obciazenie, d.Przychod - d.Koszty - obciazenie, ostrzezenia);
    }
}

/// <summary>Forma opodatkowania w symulatorze (rejestr, OCP): nowa forma to nowa klasa.</summary>
public interface IFormaSymulacjiPit
{
    /// <summary>Kod formy; wskazuje też strategię składki zdrowotnej.</summary>
    string Forma { get; }

    /// <summary>Podstawą jest przychód, więc wynik wymaga stawek ryczałtu.</summary>
    bool OdPrzychodu { get; }

    WynikFormyPit Oblicz(DaneSymulacjiPit dane, ZasadySymulacjiPit zasady);
}

/// <summary>Skala i podatek liniowy: ten sam rachunek co w rozliczeniu rocznym (<see cref="KwotyPit"/>).</summary>
public abstract class SymulacjaOdDochodu(IFormaPodatkuPit podatek, ISkladkaZdrowotnaStrategy skladka) : IFormaSymulacjiPit
{
    public string Forma => podatek.Forma;

    public bool OdPrzychodu => false;

    protected abstract bool OdliczeniaOdPodatku { get; }

    public WynikFormyPit Oblicz(DaneSymulacjiPit dane, ZasadySymulacjiPit zasady)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(zasady);
        var koszty = dane.Koszty + dane.Fundusze;
        var zdrowotna = skladka.Roczna(dane.Przychod - koszty - dane.SkladkiSpoleczne, dane.MiesiaceUbezpieczenia, zasady.Zdrowotna).Skladka;
        var k = KwotyPit.Oblicz(
            podatek,
            new DanePit(dane.Przychod, koszty, dane.Straty, dane.SkladkiSpoleczne, zdrowotna, dane.OdliczeniaOdDochodu, OdliczeniaOdPodatku ? dane.OdliczeniaOdPodatku : 0m), zasady.Pit);
        var ostrzezenia = new List<string>();
        if (podatek.OdliczaZdrowotna && zdrowotna > zasady.Pit.LimitZdrowotnej!.Kwota)
        {
            ostrzezenia.Add("pit.symulacja.limit_zdrowotnej");
        }

        if (!OdliczeniaOdPodatku && dane.OdliczeniaOdPodatku > 0m)
        {
            ostrzezenia.Add("pit.symulacja.bez_odliczen_od_podatku");
        }

        return WynikFormyPit.Z(Forma, dane, zdrowotna, k.Zdrowotna, k.Podstawa, k.Podatek, ostrzezenia);
    }
}

public sealed class SymulacjaSkala() : SymulacjaOdDochodu(new FormaSkalaPit(), new ZdrowotnaSkala())
{
    protected override bool OdliczeniaOdPodatku => true;
}

public sealed class SymulacjaLiniowy() : SymulacjaOdDochodu(new FormaLiniowyPit(), new ZdrowotnaLiniowy())
{
    protected override bool OdliczeniaOdPodatku => false;
}

/// <summary>Ryczałt: bez kosztów; odliczenia dzieli się między stawki proporcjonalnie do przychodów (art. 11 ust. 1–3, art. 12 ustawy o ryczałcie).</summary>
public sealed class SymulacjaRyczalt : IFormaSymulacjiPit
{
    private static readonly ZdrowotnaRyczalt Skladka = new();

    public string Forma => Skladka.Forma;

    public bool OdPrzychodu => true;

    public WynikFormyPit Oblicz(DaneSymulacjiPit dane, ZasadySymulacjiPit zasady)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(zasady);
        var zdrowotna = Skladka.Roczna(Math.Max(dane.Przychod - dane.SkladkiSpoleczne, 0m), dane.MiesiaceUbezpieczenia, zasady.Zdrowotna).Skladka;
        var pozostalo = Math.Max(dane.Przychod - dane.Straty - dane.SkladkiSpoleczne - dane.OdliczeniaOdDochodu, 0m);
        var odliczona = Math.Min(decimal.Round(zdrowotna * zasady.Ryczalt.OdliczanaCzescZdrowotnejProc / 100m, 2, MidpointRounding.AwayFromZero), pozostalo);
        pozostalo -= odliczona;

        // Podstawę każdej stawki i podatek zaokrągla się do pełnych złotych (art. 63 § 1 Ordynacji podatkowej).
        var podstawa = 0m;
        var podatek = 0m;
        foreach (var u in dane.StawkiRyczaltu)
        {
            var czesc = Zlote(pozostalo * u.Procent / 100m);
            podstawa += czesc;
            podatek += zasady.Ryczalt.Stawki.Single(s => s.Kod == u.Kod).Podatek(czesc);
        }

        var ostrzezenia = new List<string> { "pit.symulacja.warunki_ryczaltu" };
        if (Ryczalt.StopyRyczaltu.NiejasnyProg(zasady.Ryczalt.Stawki, dane.StawkiRyczaltu.GroupBy(u => u.Kod).ToDictionary(g => g.Key, g => dane.Przychod * g.Sum(u => u.Procent) / 100m)))
        {
            ostrzezenia.Add("pit.symulacja.wspolny_prog");
        }

        if (dane.Przychod > zasady.Ryczalt.LimitPrzychodu)
        {
            ostrzezenia.Add("pit.symulacja.limit_ryczaltu");
        }

        if (dane.OdliczeniaOdPodatku > 0m)
        {
            ostrzezenia.Add("pit.symulacja.bez_odliczen_od_podatku");
        }

        return WynikFormyPit.Z(Forma, dane, zdrowotna, odliczona, podstawa, Zlote(podatek), ostrzezenia);
    }

    private static decimal Zlote(decimal kwota) => decimal.Round(kwota, 0, MidpointRounding.AwayFromZero);
}

/// <summary>Założenia scenariusza; puste przychód i koszty bierze się z księgi.</summary>
public sealed record ZalozeniaSymulacjiPit(
    int Rok, decimal? Przychod = null, decimal? Koszty = null, string? StawkaRyczaltu = null, string? DrugaStawkaRyczaltu = null, decimal? UdzialDrugiejStawki = null, string? WariantZus = null,
    decimal? Straty = null, decimal? OdliczeniaOdDochodu = null, decimal? OdliczeniaOdPodatku = null);

public readonly record struct ScenariuszPitId(Guid Value) : IStronglyTypedId;

/// <summary>Zapisane założenia symulacji. Wynik zawsze liczy się od nowa, z aktualnych zasad i księgi.</summary>
public sealed class ScenariuszPit : AggregateRoot<ScenariuszPitId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNazwy = 120;

    private ScenariuszPit()
        : base(new ScenariuszPitId(Guid.AllBitsSet))
    {
    }

    private ScenariuszPit(ScenariuszPitId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    public ZalozeniaSymulacjiPit Zalozenia { get; private set; } = null!;

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<ScenariuszPit> Utworz(ScenariuszPitId id, TenantId tenantId, string? nazwa, ZalozeniaSymulacjiPit zalozenia, DateTimeOffset teraz)
    {
        if (string.IsNullOrWhiteSpace(nazwa) || nazwa.Trim().Length > MaksymalnaDlugoscNazwy)
        {
            return Error.Validation(
                "pit.scenariusz_niepoprawny", "Dane scenariusza są niepoprawne.", new Dictionary<string, string[]> { ["nazwa"] = [$"Podaj nazwę do {MaksymalnaDlugoscNazwy} znaków."] });
        }

        return new ScenariuszPit(id) { TenantId = tenantId, Nazwa = nazwa.Trim(), Zalozenia = zalozenia, UtworzonoO = teraz };
    }
}
