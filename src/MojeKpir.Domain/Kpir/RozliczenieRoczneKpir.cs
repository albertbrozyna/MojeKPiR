using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kpir;

/// <summary>Źródło remanentu (spisu z natury) w rozliczeniu rocznym: przyczyna spisu i rok względem roku rozliczenia (np. <c>-1</c> = rok poprzedni).</summary>
public sealed record ZrodloRemanentuKpir(string Przyczyna, int RokWzgledny);

/// <summary>
/// Reguła rozliczenia rocznego księgi (<c>kpir.rozliczenie_roczne</c>, objaśnienia 21–22 do wzoru): które pola wzoru składają się na przychód, zakup,
/// koszty uboczne i wydatki oraz które spisy z natury są remanentem początkowym i końcowym (kolejność = pierwszeństwo, § 20 ust. 2 — spis na koniec
/// poprzedniego roku zastępuje spis na 1 stycznia). Kody pól odwołują się do wzoru (<see cref="WzorKpir"/>), więc numeracja kolumn pozostaje w danych.
/// </summary>
public sealed record RozliczenieRoczneKpir(
    string PolePrzychodu,
    string PoleZakupuTowarow,
    string PoleKosztowUbocznych,
    string PoleWydatkow,
    IReadOnlyList<ZrodloRemanentuKpir> RemanentPoczatkowy,
    IReadOnlyList<ZrodloRemanentuKpir> RemanentKoncowy)
{
    /// <summary>Spójność z wzorem: wskazane pola istnieją i są kwotowe; źródła remanentu niepuste i z przyczynami ze słownika.</summary>
    public Result Waliduj(WzorKpir wzor, IReadOnlyList<PrzyczynaSpisuZNatury> przyczyny)
    {
        ArgumentNullException.ThrowIfNull(wzor);
        ArgumentNullException.ThrowIfNull(przyczyny);
        var pola = new[] { PolePrzychodu, PoleZakupuTowarow, PoleKosztowUbocznych, PoleWydatkow };
        if (pola.Any(kod => wzor.Pole(kod) is not { Rodzaj: RodzajPolaKpir.Kwota }))
        {
            return Error.Validation("kpir.rozliczenie_niepoprawne", "Reguła rozliczenia rocznego wskazuje pole spoza wzoru księgi albo pole niekwotowe.");
        }

        var zrodla = RemanentPoczatkowy.Concat(RemanentKoncowy).ToList();
        if (RemanentPoczatkowy.Count == 0 || RemanentKoncowy.Count == 0
            || zrodla.Any(z => przyczyny.All(p => p.Kod != z.Przyczyna) || z.RokWzgledny is < -1 or > 0))
        {
            return Error.Validation("kpir.rozliczenie_niepoprawne", "Reguła rozliczenia rocznego ma niepoprawne źródła remanentu.");
        }

        return Result.Success();
    }
}

/// <summary>Wynik obliczenia dochodu rocznego wg objaśnienia 22 (wszystkie kwoty w PLN, zaokrąglone do groszy).</summary>
public sealed record DochodRocznyKpir(
    decimal Przychod,
    decimal RemanentPoczatkowy,
    decimal ZakupTowarow,
    decimal KosztyUboczne,
    decimal RemanentKoncowy,
    decimal Wydatki,
    decimal WynagrodzeniaWNaturze,
    decimal KosztyUzyskaniaPrzychodu,
    decimal Dochod);

/// <summary>Obliczenia roczne księgi — czyste funkcje (bez dostępu do danych), sprawdzone przykładem z objaśnienia 24 do wzoru.</summary>
public static class RozliczenieRoczne
{
    /// <summary>
    /// Dochód = przychód (kol. „razem przychód”) − koszty; koszty = remanent początkowy + zakup towarów i materiałów + koszty uboczne − remanent końcowy
    /// + wydatki (kol. „razem wydatki”) − wynagrodzenia w naturze ujęte w innych kolumnach (objaśnienie 22). Wynik ujemny to strata.
    /// </summary>
    public static DochodRocznyKpir ObliczDochod(
        decimal przychod, decimal remanentPoczatkowy, decimal zakupTowarow, decimal kosztyUboczne, decimal remanentKoncowy, decimal wydatki, decimal wynagrodzeniaWNaturze)
    {
        var koszty = remanentPoczatkowy + zakupTowarow + kosztyUboczne - remanentKoncowy + wydatki - wynagrodzeniaWNaturze;
        return new DochodRocznyKpir(
            Z(przychod), Z(remanentPoczatkowy), Z(zakupTowarow), Z(kosztyUboczne), Z(remanentKoncowy), Z(wydatki), Z(wynagrodzeniaWNaturze), Z(koszty), Z(przychod - koszty));
    }

    /// <summary>
    /// Wskaźnik kosztów ubocznych zakupu w procentach (objaśnienie 21): suma kosztów ubocznych × 100 / wartość zakupu; <c>null</c>, gdy zakupu nie było
    /// (dzielenie przez zero — wskaźnik nie istnieje).
    /// </summary>
    public static decimal? WskaznikKosztowUbocznych(decimal kosztyUboczne, decimal zakupTowarow) =>
        zakupTowarow > 0 ? Math.Round(kosztyUboczne * 100m / zakupTowarow, 2, MidpointRounding.AwayFromZero) : null;

    private static decimal Z(decimal wartosc) => Math.Round(wartosc, 2, MidpointRounding.AwayFromZero);
}
