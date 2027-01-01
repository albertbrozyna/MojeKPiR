namespace MojeKpir.Domain.Zus;

/// <summary>Przychód i dochód z działalności w poprzednim roku kalendarzowym oraz liczba dni jej prowadzenia (art. 18c ustawy o s.u.s.).</summary>
public sealed record DaneRokuPoprzedniegoZus(decimal Przychod, decimal Dochod, int DniDzialalnosci);

public sealed record KontekstPodstawyZus(int Rok, KwotyRoczneZus Kwoty, ZasadySkladekZus Zasady, DaneRokuPoprzedniegoZus? PoprzedniRok);

/// <summary>Najniższa podstawa składek społecznych; <see cref="Ostrzezenie"/> — kod, gdy warunków ulgi nie da się potwierdzić i przyjęto podstawę pełną.</summary>
public sealed record NajnizszaPodstawaZus(decimal Podstawa, string? Ostrzezenie = null);

/// <summary>Wariant składek społecznych (rejestr, OCP): nowy wariant to nowa klasa i rodzaj ulgi. Wyższy <see cref="Priorytet"/> wygrywa, gdy ulgi zachodzą na siebie.</summary>
public interface IWariantSkladekSpolecznych
{
    string Kod { get; }

    /// <summary>Kod ulgi firmy uruchamiającej wariant; <c>null</c> — wariant domyślny.</summary>
    string? RodzajUlgi { get; }

    int Priorytet { get; }

    /// <summary>Czy w dniach objętych wariantem przedsiębiorca podlega ubezpieczeniom społecznym.</summary>
    bool PodlegaUbezpieczeniom { get; }

    /// <summary>Składki finansuje budżet państwa — podstawa istnieje, ale nie ma kwoty do zapłaty.</summary>
    bool ZwolnionyZOplacania { get; }

    /// <summary>Czy wariant da się przyjąć na cały rok w symulacji; zwolnienia i zawieszenie dotyczą tylko wybranych okresów.</summary>
    bool NaCalyRok => !ZwolnionyZOplacania;

    NajnizszaPodstawaZus Podstawa(KontekstPodstawyZus kontekst);
}

public sealed class PelnyZus : IWariantSkladekSpolecznych
{
    public const string KodWariantu = "Pelny";

    public string Kod => KodWariantu;

    public string? RodzajUlgi => null;

    public int Priorytet => 0;

    public bool PodlegaUbezpieczeniom => true;

    public bool ZwolnionyZOplacania => false;

    public NajnizszaPodstawaZus Podstawa(KontekstPodstawyZus kontekst) => new(Pelna(kontekst));

    /// <summary>60% prognozowanego przeciętnego wynagrodzenia (art. 18 ust. 8).</summary>
    internal static decimal Pelna(KontekstPodstawyZus k)
    {
        ArgumentNullException.ThrowIfNull(k);
        return KwotaZus.Procent(k.Kwoty.PrognozowanePrzecietne, k.Zasady.PodstawaPelnaProc);
    }

    /// <summary>30% minimalnego wynagrodzenia (art. 18a ust. 1, dolna granica z art. 18c ust. 2).</summary>
    internal static decimal Preferencyjna(KontekstPodstawyZus k)
    {
        ArgumentNullException.ThrowIfNull(k);
        return KwotaZus.Procent(k.Kwoty.MinimalneWynagrodzenie, k.Zasady.PodstawaPreferencyjnaProc);
    }
}

public sealed class PreferencyjnyZus : IWariantSkladekSpolecznych
{
    public string Kod => "PreferencyjnyZus";

    public string? RodzajUlgi => Kod;

    public int Priorytet => 20;

    public bool PodlegaUbezpieczeniom => true;

    public bool ZwolnionyZOplacania => false;

    public NajnizszaPodstawaZus Podstawa(KontekstPodstawyZus kontekst) => new(PelnyZus.Preferencyjna(kontekst));
}

/// <summary>Mały ZUS Plus: połowa przeciętnego miesięcznego dochodu z poprzedniego roku, między 30% minimalnego a 60% przeciętnego wynagrodzenia (art. 18c).</summary>
public sealed class MalyZusPlus : IWariantSkladekSpolecznych
{
    public string Kod => "MalyZusPlus";

    public string? RodzajUlgi => Kod;

    public int Priorytet => 10;

    public bool PodlegaUbezpieczeniom => true;

    public bool ZwolnionyZOplacania => false;

    public NajnizszaPodstawaZus Podstawa(KontekstPodstawyZus kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var pelna = PelnyZus.Pelna(kontekst);
        if (kontekst.PoprzedniRok is not { } poprzedni)
        {
            return new(pelna, "zus.ostrzezenie.mzp_brak_danych");
        }

        var z = kontekst.Zasady.MalyZusPlus;
        if (poprzedni.DniDzialalnosci < z.MinDniDzialalnosci)
        {
            return new(pelna, "zus.ostrzezenie.mzp_dni");
        }

        // Limit przychodu proporcjonalnie do dni prowadzenia działalności (ust. 7).
        var dniRoku = DateTime.IsLeapYear(kontekst.Rok - 1) ? 366 : 365;
        var limit = poprzedni.DniDzialalnosci >= dniRoku ? z.LimitPrzychodu : KwotaZus.Grosze(z.LimitPrzychodu / dniRoku * poprzedni.DniDzialalnosci);
        if (poprzedni.Przychod > limit)
        {
            return new(pelna, "zus.ostrzezenie.mzp_limit");
        }

        var przecietny = KwotaZus.Grosze(Math.Max(poprzedni.Dochod, 0m) * z.DniMiesiaca / poprzedni.DniDzialalnosci);
        var podstawa = KwotaZus.Grosze(przecietny * z.Wspolczynnik);
        return new(Math.Min(Math.Max(podstawa, PelnyZus.Preferencyjna(kontekst)), pelna));
    }
}

/// <summary>Ulga na start (art. 18 Prawa przedsiębiorców): brak ubezpieczeń społecznych, zostaje składka zdrowotna.</summary>
public sealed class UlgaNaStartZus : IWariantSkladekSpolecznych
{
    public string Kod => "UlgaNaStart";

    public string? RodzajUlgi => Kod;

    public int Priorytet => 30;

    public bool PodlegaUbezpieczeniom => false;

    public bool ZwolnionyZOplacania => false;

    public NajnizszaPodstawaZus Podstawa(KontekstPodstawyZus kontekst) => new(0m);
}

/// <summary>Zawieszenie działalności: w tych dniach nie ma obowiązku ubezpieczeń społecznych (art. 13 pkt 4 i art. 36a ust. 2 ustawy o s.u.s.).</summary>
public sealed class ZawieszenieZus : IWariantSkladekSpolecznych
{
    public string Kod => Firmy.ZawieszenieDzialalnosci.Rodzaj;

    public string? RodzajUlgi => Kod;

    public int Priorytet => 50;

    public bool NaCalyRok => false;

    public bool PodlegaUbezpieczeniom => false;

    public bool ZwolnionyZOplacania => false;

    public NajnizszaPodstawaZus Podstawa(KontekstPodstawyZus kontekst) => new(0m);
}

/// <summary>Zwolnienie z opłacania składek społecznych za jeden miesiąc w roku (art. 17a ustawy o s.u.s.).</summary>
public sealed class WakacjeSkladkowe : IWariantSkladekSpolecznych
{
    public const string KodUlgi = "WakacjeSkladkowe";

    public string Kod => KodUlgi;

    public string? RodzajUlgi => KodUlgi;

    public int Priorytet => 40;

    public bool PodlegaUbezpieczeniom => true;

    public bool ZwolnionyZOplacania => true;

    public NajnizszaPodstawaZus Podstawa(KontekstPodstawyZus kontekst) => new(0m);
}
