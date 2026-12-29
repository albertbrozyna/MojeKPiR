using System.Globalization;
using MojeKpir.Domain.Pit;

namespace MojeKpir.Domain.Ryczalt;

/// <summary>Kolumna przychodów wzoru ewidencji (np. kolumna 11 — przychód opodatkowany stawką 12%).</summary>
public sealed record KolumnaEwidencji(int Kolumna, decimal Stopa);

/// <summary>Układ kolumn kwotowych ewidencji przychodów (<c>ryczalt.ewidencja</c>) — załącznik do rozporządzenia o ewidencji.</summary>
public sealed record WzorEwidencji(string Wersja, IReadOnlyList<KolumnaEwidencji> Kolumny, int KolumnaRazem, int KolumnaUwag);

/// <summary>Terminy ryczałtu (<c>ryczalt.terminy</c>).</summary>
public sealed record TerminyRyczaltu(int DzienWplaty, int MiesiacZeznania, int DzienZeznania);

/// <summary>Przychód z poprzedniego roku uprawniający do ryczałtu kwartalnego (<c>ryczalt.kwartalnie</c>).</summary>
public sealed record WarunekKwartalny(decimal LimitPrzychodu);

/// <summary>Rozbicie przychodów wg kodów stawek na faktyczne stopy procentowe — istotne dla stawek z progiem (8,5% do 100 000 zł, 12,5% od nadwyżki).</summary>
public static class StopyRyczaltu
{
    /// <summary>Klucz kolumny, np. <c>12_5</c> — bez kropki, bo kropka rozdziela ścieżkę pola w metadanych.</summary>
    public static string Klucz(decimal stopa) => stopa.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', '_');

    /// <summary>
    /// Czy przychody z kilku stawek o wspólnym progu (12,5% i 15% od nadwyżki ponad te same 100 000 zł) razem go przekraczają. Ustawa nie mówi, której części przychodu
    /// przypisać kwotę do progu, więc program takiego podziału nie zgaduje (O-16c-1).
    /// </summary>
    public static bool NiejasnyProg(IReadOnlyList<StawkaRyczaltu> stawki, IReadOnlyDictionary<string, decimal> narastajaco)
    {
        ArgumentNullException.ThrowIfNull(stawki);
        ArgumentNullException.ThrowIfNull(narastajaco);
        return stawki.Where(s => s is { Prog: not null, StopaPowyzej: not null } && narastajaco.GetValueOrDefault(s.Kod) != 0m).GroupBy(s => (s.Stopa, s.Prog))
            .Any(g => g.Count() > 1 && g.Sum(s => narastajaco[s.Kod]) > g.Key.Prog);
    }

    /// <summary>Kwoty wg stóp przy przychodach narastająco od początku roku; stawki spoza <paramref name="stawki"/> są błędem wywołującego.</summary>
    public static IReadOnlyDictionary<decimal, decimal> Rozbij(IReadOnlyList<StawkaRyczaltu> stawki, IReadOnlyDictionary<string, decimal> narastajaco)
    {
        ArgumentNullException.ThrowIfNull(stawki);
        ArgumentNullException.ThrowIfNull(narastajaco);
        var wynik = new SortedDictionary<decimal, decimal>(Comparer<decimal>.Create((a, b) => b.CompareTo(a)));
        foreach (var (kod, kwota) in narastajaco)
        {
            var stawka = stawki.FirstOrDefault(s => s.Kod == kod) ?? throw new ArgumentException($"Nieznana stawka ryczałtu {kod}.", nameof(narastajaco));
            var powyzej = stawka is { Prog: { } prog, StopaPowyzej: not null } ? Math.Max(kwota - prog, 0m) : 0m;
            wynik[stawka.Stopa] = wynik.GetValueOrDefault(stawka.Stopa) + kwota - powyzej;
            if (powyzej != 0m)
            {
                wynik[stawka.StopaPowyzej!.Value] = wynik.GetValueOrDefault(stawka.StopaPowyzej.Value) + powyzej;
            }
        }

        return wynik;
    }

    /// <summary>Kwoty jednego zapisu wg stóp: różnica rozbicia po zapisie i przed nim (działa też dla zapisów z minusem).</summary>
    public static IReadOnlyDictionary<string, decimal> Kolumny(
        IReadOnlyList<StawkaRyczaltu> stawki, IReadOnlyDictionary<string, decimal> dotychczas, IReadOnlyDictionary<string, decimal> zapis)
    {
        ArgumentNullException.ThrowIfNull(dotychczas);
        ArgumentNullException.ThrowIfNull(zapis);
        var przed = Rozbij(stawki, zapis.Keys.ToDictionary(k => k, k => dotychczas.GetValueOrDefault(k)));
        var po = Rozbij(stawki, zapis.ToDictionary(p => p.Key, p => p.Value + dotychczas.GetValueOrDefault(p.Key)));
        return przed.Keys.Concat(po.Keys).Distinct().OrderByDescending(s => s).Select(s => (Stopa: s, Kwota: po.GetValueOrDefault(s) - przed.GetValueOrDefault(s)))
            .Where(p => p.Kwota != 0m).ToDictionary(p => Klucz(p.Stopa), p => p.Kwota);
    }
}
