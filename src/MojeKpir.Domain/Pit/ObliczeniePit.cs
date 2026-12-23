namespace MojeKpir.Domain.Pit;

/// <summary>Przedział skali: podatek = <paramref name="Kwota"/> + <paramref name="Stopa"/>% nadwyżki ponad <paramref name="Od"/>.</summary>
public sealed record ProgPodatkowyPit(decimal Od, decimal Stopa, decimal Kwota);

/// <summary>Skala podatkowa (<c>pit.skala</c>); przedziały rosnąco.</summary>
public sealed record SkalaPit(IReadOnlyList<ProgPodatkowyPit> Progi);

/// <summary>Stawka podatku liniowego (<c>pit.liniowy</c>).</summary>
public sealed record LiniowyPit(decimal Stopa);

/// <summary>Roczny limit odliczenia składki zdrowotnej przy podatku liniowym (<c>pit.limit_zdrowotnej</c>).</summary>
public sealed record LimitZdrowotnejPit(decimal Kwota);

public sealed record TerminyPit(int DzienZaliczki, int MiesiacZeznania, int DzienZeznania);

/// <summary>Zasady odliczania straty (<c>pit.straty</c>): liczba lat, najwyższa część straty w roku i kwota jednorazowego odliczenia.</summary>
public sealed record StratyPit(int Lata, decimal MaksProcent, decimal Jednorazowo);

public sealed record ZasadyPit(SkalaPit Skala, LiniowyPit Liniowy, LimitZdrowotnejPit? LimitZdrowotnej);

/// <summary>Podatek dochodowy wg formy opodatkowania (rejestr, OCP): nowa forma to nowa klasa.</summary>
public interface IFormaPodatkuPit
{
    /// <summary>Kod formy opodatkowania firmy.</summary>
    string Forma { get; }

    /// <summary>Czy zapłacona składka zdrowotna zmniejsza dochód (do rocznego limitu).</summary>
    bool OdliczaZdrowotna { get; }

    /// <summary>Podatek od podstawy w pełnych złotych, przed zaokrągleniem.</summary>
    decimal Podatek(decimal podstawa, ZasadyPit zasady);
}

public sealed class FormaSkalaPit : IFormaPodatkuPit
{
    public string Forma => "Skala";

    public bool OdliczaZdrowotna => false;

    public decimal Podatek(decimal podstawa, ZasadyPit zasady)
    {
        ArgumentNullException.ThrowIfNull(zasady);
        var prog = zasady.Skala.Progi.Last(p => p.Od == 0m || podstawa > p.Od);
        return Math.Max(prog.Kwota + ((podstawa - prog.Od) * prog.Stopa / 100m), 0m);
    }
}

public sealed class FormaLiniowyPit : IFormaPodatkuPit
{
    public string Forma => "Liniowy";

    public bool OdliczaZdrowotna => true;

    public decimal Podatek(decimal podstawa, ZasadyPit zasady)
    {
        ArgumentNullException.ThrowIfNull(zasady);
        return podstawa * zasady.Liniowy.Stopa / 100m;
    }
}

/// <summary>Kwoty narastająco od początku roku do końca okresu.</summary>
public sealed record DanePit(
    decimal Przychod, decimal Koszty, decimal Straty, decimal SkladkiSpoleczne, decimal ZdrowotnaZaplacona, decimal OdliczeniaOdDochodu, decimal OdliczeniaOdPodatku);

/// <summary>
/// Obliczenie podatku krok po kroku; odliczenia pokazane w wysokości faktycznie wykorzystanej (nie więcej niż pozostały dochód). <see cref="Dochod"/> ujemny oznacza stratę.
/// </summary>
public sealed record KwotyPit(
    string Forma, decimal Przychod, decimal Koszty, decimal Dochod, decimal Straty, decimal SkladkiSpoleczne, decimal Zdrowotna, decimal OdliczeniaOdDochodu, decimal Podstawa,
    decimal PodatekObliczony, decimal OdliczeniaOdPodatku, decimal Podatek)
{
    public static KwotyPit Oblicz(IFormaPodatkuPit forma, DanePit dane, ZasadyPit zasady)
    {
        ArgumentNullException.ThrowIfNull(forma);
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(zasady);
        var dochod = dane.Przychod - dane.Koszty;
        var pozostalo = Math.Max(dochod, 0m);

        decimal Odlicz(decimal kwota)
        {
            var odliczone = Math.Clamp(kwota, 0m, pozostalo);
            pozostalo -= odliczone;
            return odliczone;
        }

        var straty = Odlicz(dane.Straty);
        var spoleczne = Odlicz(dane.SkladkiSpoleczne);
        var zdrowotna = forma.OdliczaZdrowotna
            ? Odlicz(Math.Min(dane.ZdrowotnaZaplacona, zasady.LimitZdrowotnej?.Kwota ?? throw new ArgumentException("Brak limitu składki zdrowotnej.", nameof(zasady))))
            : 0m;
        var inne = Odlicz(dane.OdliczeniaOdDochodu);

        // Podstawę i podatek zaokrągla się do pełnych złotych (art. 63 § 1 Ordynacji podatkowej).
        var podstawa = Zlote(pozostalo);
        var obliczony = Zlote(forma.Podatek(podstawa, zasady));
        var odPodatku = Math.Clamp(dane.OdliczeniaOdPodatku, 0m, obliczony);
        return new(forma.Forma, dane.Przychod, dane.Koszty, dochod, straty, spoleczne, zdrowotna, inne, podstawa, obliczony, odPodatku, Zlote(obliczony - odPodatku));
    }

    private static decimal Zlote(decimal kwota) => decimal.Round(kwota, 0, MidpointRounding.AwayFromZero);
}

/// <summary>Strata z jednego roku; <paramref name="Odliczono"/> — wg roku odliczenia, <paramref name="OdliczonoWczesniej"/> — przed ewidencją w systemie.</summary>
public sealed record StrataPit(int Rok, decimal Kwota, decimal OdliczonoWczesniej, IReadOnlyDictionary<int, decimal> Odliczono)
{
    public decimal Pozostalo => Kwota - OdliczonoWczesniej - Odliczono.Values.Sum();

    /// <summary>Najwyższa kwota do odliczenia w podanym roku, łącznie z już odliczoną w tym roku (art. 9 ust. 3).</summary>
    public decimal LimitRoku(int rok, StratyPit zasady)
    {
        ArgumentNullException.ThrowIfNull(zasady);
        if (rok <= Rok || rok > Rok + zasady.Lata)
        {
            return 0m;
        }

        var polowa = decimal.Round(Kwota * zasady.MaksProcent / 100m, 2, MidpointRounding.ToZero);

        // Jednorazowe odliczenie ponad połowę straty przysługuje w jednym z lat okresu.
        var wykorzystane = OdliczonoWczesniej > polowa || Odliczono.Any(o => o.Key != rok && o.Value > polowa);
        var limit = wykorzystane ? polowa : Math.Max(polowa, Math.Min(Kwota, zasady.Jednorazowo));
        return Math.Min(limit, Pozostalo + Odliczono.GetValueOrDefault(rok));
    }
}
