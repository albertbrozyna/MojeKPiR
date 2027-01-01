namespace MojeKpir.Domain.Zus;

/// <summary>Przychód i koszty z księgi, zapłacone składki społeczne (nieujęte w kosztach) i przychód opodatkowany ryczałtem w jednym miesiącu.</summary>
public sealed record WynikMiesiacaZus(decimal Przychod, decimal Koszty, decimal SkladkiSpoleczne, decimal PrzychodRyczaltu = 0m)
{
    /// <summary>Część dochodu i przychodu z dni zawieszenia działalności: wchodzi do podatku, ale nie do składki zdrowotnej (art. 81 ust. 2zd pkt 1).</summary>
    public decimal DochodZawieszenia { get; init; }

    public decimal PrzychodRyczaltuZawieszenia { get; init; }
}

/// <summary>Wynik działalności w roku kalendarzowym w rozbiciu na 12 miesięcy.</summary>
public sealed record WynikRokuZus(int Rok, IReadOnlyList<WynikMiesiacaZus> Miesiace)
{
    /// <summary>
    /// Dochód ustalany co miesiąc narastająco (art. 81 ust. 2c): od sumy od początku roku odejmuje się zapłacone składki i dochody ustalone wcześniej.
    /// Strata nie jest dochodem — przechodzi na kolejne miesiące roku.
    /// </summary>
    public decimal DochodMiesiaca(int miesiac)
    {
        var ustalone = 0m;
        var narastajaco = 0m;
        var dochod = 0m;
        for (var i = 0; i < miesiac; i++)
        {
            var m = Miesiace[i];
            narastajaco += m.Przychod - m.Koszty - m.DochodZawieszenia - m.SkladkiSpoleczne;
            dochod = Math.Max(narastajaco - ustalone, 0m);
            ustalone += dochod;
        }

        return dochod;
    }

    /// <summary>Przychód ryczałtowca od początku roku po odjęciu zapłaconych składek społecznych (art. 81 ust. 2g).</summary>
    public decimal PrzychodOdPoczatku(int miesiac) => Math.Max(Miesiace.Take(miesiac).Sum(m => m.PrzychodRyczaltu - m.PrzychodRyczaltuZawieszenia - m.SkladkiSpoleczne), 0m);
}

public sealed record WynikSkladkiZdrowotnej(decimal PodstawaObliczen, decimal Podstawa, decimal Skladka)
{
    public static readonly WynikSkladkiZdrowotnej Brak = new(0m, 0m, 0m);
}

/// <summary>Dane do składki zdrowotnej: zasady właściwe dla formy i dochód (skala, liniowy) albo przychód (ryczałt).</summary>
public sealed record ZasadyZdrowotnej(ZdrowotnaOdDochoduZasady? OdDochodu, ZdrowotnaRyczaltZasady? Ryczalt);

/// <summary>Składka zdrowotna wg formy opodatkowania (rejestr, OCP): nowa forma to nowa klasa i dane reguł.</summary>
public interface ISkladkaZdrowotnaStrategy
{
    /// <summary>Kod formy opodatkowania firmy.</summary>
    string Forma { get; }

    /// <summary>Podstawą jest przychód z miesiąca składki; w przeciwnym razie dochód z miesiąca poprzedniego (rok składkowy od lutego).</summary>
    bool OdPrzychodu { get; }

    WynikSkladkiZdrowotnej Miesieczna(decimal kwota, ZasadyZdrowotnej zasady);

    /// <summary>Składka roczna od rocznego dochodu albo przychodu i liczby miesięcy podlegania ubezpieczeniu.</summary>
    WynikSkladkiZdrowotnej Roczna(decimal kwota, int miesiace, ZasadyZdrowotnej zasady);
}

public abstract class ZdrowotnaOdDochodu : ISkladkaZdrowotnaStrategy
{
    public abstract string Forma { get; }

    public bool OdPrzychodu => false;

    protected abstract decimal Stopa(ZdrowotnaOdDochoduZasady zasady);

    public WynikSkladkiZdrowotnej Miesieczna(decimal kwota, ZasadyZdrowotnej zasady) => Oblicz(kwota, 1, zasady);

    public WynikSkladkiZdrowotnej Roczna(decimal kwota, int miesiace, ZasadyZdrowotnej zasady) => Oblicz(kwota, miesiace, zasady);

    /// <summary>Stopa formy od dochodu, nie mniej niż stopa minimalna od minimalnej podstawy (art. 79 ust. 1, art. 79a, art. 81 ust. 2b i 2d).</summary>
    private WynikSkladkiZdrowotnej Oblicz(decimal kwota, int miesiace, ZasadyZdrowotnej zasady)
    {
        ArgumentNullException.ThrowIfNull(zasady);
        var z = zasady.OdDochodu ?? throw new ArgumentException("Brak zasad składki od dochodu.", nameof(zasady));
        var minimum = z.PodstawaMinimalna * miesiace;
        var podstawa = Math.Max(kwota, minimum);
        return new(kwota, podstawa, Math.Max(KwotaZus.Procent(podstawa, Stopa(z)), KwotaZus.Procent(minimum, z.StopaMinimalna)));
    }
}

public sealed class ZdrowotnaSkala : ZdrowotnaOdDochodu
{
    public override string Forma => "Skala";

    protected override decimal Stopa(ZdrowotnaOdDochoduZasady zasady) => zasady.StopaSkala;
}

public sealed class ZdrowotnaLiniowy : ZdrowotnaOdDochodu
{
    public override string Forma => "Liniowy";

    protected override decimal Stopa(ZdrowotnaOdDochoduZasady zasady) => zasady.StopaLiniowy;
}

public sealed class ZdrowotnaRyczalt : ISkladkaZdrowotnaStrategy
{
    public string Forma => "Ryczalt";

    public bool OdPrzychodu => true;

    public WynikSkladkiZdrowotnej Miesieczna(decimal kwota, ZasadyZdrowotnej zasady) => Roczna(kwota, 1, zasady);

    public WynikSkladkiZdrowotnej Roczna(decimal kwota, int miesiace, ZasadyZdrowotnej zasady)
    {
        ArgumentNullException.ThrowIfNull(zasady);
        var z = zasady.Ryczalt ?? throw new ArgumentException("Brak zasad składki przy ryczałcie.", nameof(zasady));
        var podstawa = z.PodstawaMiesieczna(kwota) * miesiace;
        return new(kwota, podstawa, KwotaZus.Procent(podstawa, z.Stopa));
    }
}
