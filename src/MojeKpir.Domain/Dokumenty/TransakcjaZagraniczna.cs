using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Okresy;

namespace MojeKpir.Domain.Dokumenty;

/// <summary>Okres, w którym wykazuje się dostawę ze stawką 0%, gdy dowody przyszły po terminie deklaracji za okres powstania obowiązku.</summary>
public enum UjeciePoznychDowodow
{
    /// <summary>Zawsze okres powstania obowiązku, w razie potrzeby korektą (WDT — art. 42 ust. 12a).</summary>
    OkresObowiazku = 1,

    /// <summary>Następny okres, a po jego terminie — okres otrzymania dowodów (eksport — art. 41 ust. 7 i 9).</summary>
    OkresOtrzymania = 2,
}

/// <summary>
/// Dowody warunkujące stawkę 0%: <paramref name="Powod"/> — kod zdarzenia, na które czeka zapis ewidencji; liczby okresów wskazują okres następujący po
/// okresie obowiązku, za który bez dowodów należy się już stawka krajowa.
/// </summary>
public sealed record DowodyTransakcji(string Powod, UjeciePoznychDowodow PozneDowody, int OkresyDoStawkiKrajowejMiesieczne, int OkresyDoStawkiKrajowejKwartalne)
{
    public int OkresyDoStawkiKrajowej(RodzajOkresu rodzaj) => rodzaj == RodzajOkresu.Miesiac ? OkresyDoStawkiKrajowejMiesieczne : OkresyDoStawkiKrajowejKwartalne;
}

/// <summary>
/// Rodzaj sprzedaży zagranicznej z reguły <c>vat.transakcje_zagraniczne</c> (ADR-085). <paramref name="Kod"/> pełni na pozycji faktury rolę klucza stawki,
/// a podatek krajowy wynosi zero. <paramref name="DzienObowiazku"/> — dzień miesiąca następującego po dostawie, z którym obowiązek powstaje najpóźniej, jeśli
/// wcześniej nie wystawiono faktury (<c>null</c> — zasady ogólne). <paramref name="PoleJpkWTym"/> — pole „w tym” obok podstawowego.
/// </summary>
public sealed record TransakcjaZagraniczna(
    string Kod, bool WymagaNumeruVatUe, IReadOnlyList<string> WykluczonePrefiksy, string? Adnotacja, bool BezFakturyZaliczkowej, bool WliczanaDoLimituZwolnienia,
    int? DzienObowiazku, DowodyTransakcji? Dowody, int PoleJpk, int? PoleJpkWTym, string Jednostka)
{
    /// <summary>Numer nabywcy ważny co do formatu i wydany w kraju, którego dotyczy transakcja (istnienie numeru potwierdza dopiero VIES).</summary>
    public bool NumerWlasciwy(string? numer) =>
        NumerVatUe.Create(numer) is { IsSuccess: true, Value: var n } && !WykluczonePrefiksy.Contains(n.Prefiks, StringComparer.Ordinal);

    /// <summary>Dzień powstania obowiązku: ogólny albo wcześniejszy z dni — wystawienia faktury i granicznego (art. 20 ust. 1).</summary>
    public DateOnly Obowiazek(DateOnly dostawa, DateOnly wystawienie) => ObowiazekGraniczny.Dzien(DzienObowiazku, dostawa, wystawienie);
}

/// <summary>Obowiązek powstający z wystawieniem faktury, najpóźniej wskazanego dnia miesiąca następującego po dostawie (art. 20 ust. 1 i 5).</summary>
public static class ObowiazekGraniczny
{
    public static DateOnly Dzien(int? dzienMiesiaca, DateOnly dostawa, DateOnly wystawienie)
    {
        if (dzienMiesiaca is not { } dzien)
        {
            return dostawa;
        }

        var graniczny = new DateOnly(dostawa.Year, dostawa.Month, 1).AddMonths(1).AddDays(dzien - 1);
        return wystawienie < graniczny ? wystawienie : graniczny;
    }
}
