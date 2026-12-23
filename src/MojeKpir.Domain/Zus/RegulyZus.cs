namespace MojeKpir.Domain.Zus;

/// <summary>Mały ZUS Plus (art. 18c ustawy o s.u.s.): limit przychodu, współczynnik i okres korzystania.</summary>
public sealed record MalyZusPlusZasady(decimal LimitPrzychodu, decimal Wspolczynnik, int DniMiesiaca, int MinDniDzialalnosci, int MaksMiesiecy, int OkresMiesiecy);

/// <summary>Zasady składek społecznych z danych reguł (<c>zus.zasady_skladek</c>); stopy i procenty w punktach procentowych.</summary>
public sealed record ZasadySkladekZus(
    decimal StopaEmerytalna, decimal StopaRentowa, decimal StopaChorobowa, decimal StopaWypadkowaMalychPlatnikow, decimal StopaWypadkowaMin, decimal StopaWypadkowaMax,
    decimal PodstawaPelnaProc, decimal PodstawaPreferencyjnaProc, decimal KrotnoscLimituRocznego, decimal LimitChorobowegoProc, int DzienTerminu, int MiesiaceUlgiNaStart,
    int MiesiacePreferencyjne, MalyZusPlusZasady MalyZusPlus)
{
    /// <summary>Termin zapłaty składek za miesiąc (art. 47 ust. 1 pkt 4), bez przesunięcia na dzień roboczy.</summary>
    public DateOnly Termin(DateOnly miesiac) => MiesiacZus.Poczatek(miesiac).AddMonths(1).AddDays(DzienTerminu - 1);
}

/// <summary>Kwoty ogłaszane na rok kalendarzowy (<c>zus.kwoty_roczne</c>).</summary>
public sealed record KwotyRoczneZus(decimal MinimalneWynagrodzenie, decimal PrognozowanePrzecietne);

/// <summary>Stopy Funduszu Pracy i Funduszu Solidarnościowego z ustawy budżetowej (<c>zus.fundusze</c>).</summary>
public sealed record FunduszeZus(decimal StopaFunduszPracy, decimal StopaFunduszSolidarnosciowy);

/// <summary>Składka zdrowotna od dochodu (<c>zus.zdrowotna</c>) — wersja reguły obejmuje rok składkowy od 1 lutego do 31 stycznia.</summary>
public sealed record ZdrowotnaOdDochoduZasady(
    decimal MinimalneWynagrodzenie, decimal ProcentMinimum, decimal StopaSkala, decimal StopaLiniowy, decimal StopaMinimalna, int MiesiacRozliczeniaRocznego)
{
    public decimal PodstawaMinimalna => KwotaZus.Procent(MinimalneWynagrodzenie, ProcentMinimum);
}

public sealed record ProgRyczaltuZus(decimal? PrzychodDo, decimal Procent);

/// <summary>Składka zdrowotna przy ryczałcie (<c>zus.zdrowotna_ryczalt</c>): podstawa zależna od progu przychodu od początku roku.</summary>
public sealed record ZdrowotnaRyczaltZasady(decimal PrzecietneWynagrodzenie, decimal Stopa, int MiesiacRozliczeniaRocznego, IReadOnlyList<ProgRyczaltuZus> Progi)
{
    public decimal PodstawaMiesieczna(decimal przychod) =>
        KwotaZus.Procent(PrzecietneWynagrodzenie, Progi.First(p => p.PrzychodDo is null || przychod <= p.PrzychodDo).Procent);
}

public static class KwotaZus
{
    /// <summary>Zaokrąglenie do groszy: końcówka od 0,5 grosza w górę (art. 18c ust. 3 ustawy o s.u.s.).</summary>
    public static decimal Grosze(decimal kwota) => decimal.Round(kwota, 2, MidpointRounding.AwayFromZero);

    public static decimal Procent(decimal kwota, decimal procent) => Grosze(kwota * procent / 100m);
}

public static class MiesiacZus
{
    public static DateOnly Poczatek(DateOnly dzien) => new(dzien.Year, dzien.Month, 1);

    public static int Dni(DateOnly miesiac) => DateTime.DaysInMonth(miesiac.Year, miesiac.Month);
}
