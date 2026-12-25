namespace MojeKpir.Application.Raporty;

/// <summary>
/// Kolumna raportu: pole źródła, a opcjonalnie funkcja podsumowania (<see cref="FunkcjeRaportu"/>) albo przedział daty (<see cref="PrzedzialyRaportu"/>).
/// <paramref name="Etykieta"/> — własny nagłówek: język → tekst.
/// </summary>
public sealed record KolumnaRaportu(string Pole, string? Funkcja = null, string? Przedzial = null, IReadOnlyDictionary<string, string>? Etykieta = null);

/// <summary>Filtr wierszy źródła. <paramref name="Pytaj"/> — wartość podaje się przy uruchomieniu (zapisana jest domyślną); pusta odpowiedź wyłącza filtr.</summary>
public sealed record FiltrRaportu(
    string Pole, string Operator, IReadOnlyList<string>? Wartosci = null, bool Pytaj = false, IReadOnlyDictionary<string, string>? Etykieta = null);

/// <summary>Sortowanie według kolumny o podanym numerze (od 0).</summary>
public sealed record SortowanieRaportu(int Kolumna, bool Malejaco = false);

/// <summary>
/// Raport opisany danymi (ADR-102): źródło z rejestru, kolumny, filtry, sumy i sortowanie. Wyłącznie nazwy z rejestrów i wartości — bez SQL i wyrażeń.
/// Gdy choć jedna kolumna ma funkcję, pozostałe są grupowaniem.
/// </summary>
public sealed record DefinicjaRaportu(
    string Zrodlo,
    IReadOnlyList<KolumnaRaportu> Kolumny,
    IReadOnlyList<FiltrRaportu>? Filtry = null,
    IReadOnlyList<SortowanieRaportu>? Sortowanie = null,
    string? Okres = null,
    bool Podsumowanie = true,
    bool Wykres = false);

/// <summary>Funkcje podsumowania kolumny.</summary>
public static class FunkcjeRaportu
{
    public const string Suma = "suma";
    public const string Srednia = "srednia";
    public const string Minimum = "min";
    public const string Maksimum = "max";
    public const string Liczba = "liczba";

    public static readonly IReadOnlyList<string> Wszystkie = [Suma, Srednia, Minimum, Maksimum, Liczba];

    /// <summary>Funkcje dozwolone dla pola: średnia i suma tylko tam, gdzie dodawanie ma sens.</summary>
    public static IReadOnlyList<string> Dla(ReportSourceField pole)
    {
        ArgumentNullException.ThrowIfNull(pole);
        return pole.Summable ? Wszystkie
            : pole.Type is ReportColumnType.Date or ReportColumnType.Whole or ReportColumnType.Number ? [Minimum, Maksimum, Liczba]
            : [Liczba];
    }
}

/// <summary>Przedziały, do których można sprowadzić datę przy grupowaniu.</summary>
public static class PrzedzialyRaportu
{
    public const string Miesiac = "miesiac";
    public const string Kwartal = "kwartal";
    public const string Rok = "rok";

    public static readonly IReadOnlyList<string> Wszystkie = [Miesiac, Kwartal, Rok];

    public static string Etykieta(string przedzial, DateOnly data) => przedzial switch
    {
        Miesiac => FormattableString.Invariant($"{data.Year:D4}-{data.Month:D2}"),
        Kwartal => FormattableString.Invariant($"{data.Year:D4}-Q{((data.Month - 1) / 3) + 1}"),
        _ => FormattableString.Invariant($"{data.Year:D4}"),
    };
}

/// <summary>Okresy domyślne raportu, liczone od dnia uruchomienia.</summary>
public static class OkresyRaportu
{
    public const string BiezacyMiesiac = "biezacy_miesiac";
    public const string PoprzedniMiesiac = "poprzedni_miesiac";
    public const string BiezacyKwartal = "biezacy_kwartal";
    public const string PoprzedniKwartal = "poprzedni_kwartal";
    public const string BiezacyRok = "biezacy_rok";
    public const string PoprzedniRok = "poprzedni_rok";
    public const string Ostatnie12Miesiecy = "ostatnie_12_miesiecy";

    public static readonly IReadOnlyList<string> Wszystkie =
        [BiezacyMiesiac, PoprzedniMiesiac, BiezacyKwartal, PoprzedniKwartal, BiezacyRok, PoprzedniRok, Ostatnie12Miesiecy];

    public static (DateOnly Od, DateOnly Do) Zakres(string? okres, DateOnly dzis)
    {
        var miesiac = new DateOnly(dzis.Year, dzis.Month, 1);
        var kwartal = miesiac.AddMonths(-((dzis.Month - 1) % 3));
        var rok = new DateOnly(dzis.Year, 1, 1);
        return okres switch
        {
            BiezacyMiesiac => (miesiac, miesiac.AddMonths(1).AddDays(-1)),
            PoprzedniMiesiac => (miesiac.AddMonths(-1), miesiac.AddDays(-1)),
            BiezacyKwartal => (kwartal, kwartal.AddMonths(3).AddDays(-1)),
            PoprzedniKwartal => (kwartal.AddMonths(-3), kwartal.AddDays(-1)),
            PoprzedniRok => (rok.AddYears(-1), rok.AddDays(-1)),
            Ostatnie12Miesiecy => (miesiac.AddMonths(-11), miesiac.AddMonths(1).AddDays(-1)),
            _ => (rok, rok.AddYears(1).AddDays(-1)),
        };
    }
}
