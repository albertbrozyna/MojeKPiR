using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kpir;

/// <summary>Rodzaj wartości pola księgi.</summary>
public enum RodzajPolaKpir
{
    LiczbaPorzadkowa,
    Data,
    NumerKsef,
    Tekst,
    IdentyfikatorPodatkowy,
    Kwota,
}

/// <summary>Grupa pola we wzorze (nagłówek grupy kolumn na wydruku, przypisanie do przychodów/kosztów).</summary>
public enum GrupaPolaKpir
{
    Ewidencyjna,
    Dowod,
    Kontrahent,
    Opis,
    Przychod,
    ZakupTowarow,
    Wydatki,
    Wolna,
    BadaniaIRozwoj,
    Uwagi,
}

/// <summary>Sumowanie kolumny wg objaśnień wzoru (np. kol. 9–16 po miesiącu, kol. B+R po roku).</summary>
public enum SumowaniePolaKpir
{
    Brak,
    Miesieczne,
    Roczne,
}

/// <summary>
/// Pole (kolumna lub jej część) wzoru księgi. <see cref="Kolumna"/> to numer kolumny we wzorze; jedna kolumna może mieć
/// kilka pól (np. B+R: opis i wartość). <see cref="SumaZ"/> — pole wyliczane jako suma innych pól kwotowych (np. „razem przychód (9+10)”).
/// <see cref="PolaJpk"/> — elementy struktury JPK, do których trafia pole (numeracja JPK nie musi odpowiadać numerom kolumn).
/// </summary>
public sealed record PoleKpir(
    int Kolumna,
    string Kod,
    RodzajPolaKpir Rodzaj,
    GrupaPolaKpir Grupa,
    SumowaniePolaKpir Sumowanie = SumowaniePolaKpir.Brak,
    IReadOnlyList<string>? SumaZ = null,
    bool PustyDlaZapisowZbiorczych = false,
    bool PustyGdyIdentyfikator = false,
    IReadOnlyList<string>? PolaJpk = null);

/// <summary>
/// Wzór podatkowej księgi przychodów i rozchodów jako dane (reguła <c>kpir.wzor</c> z datą obowiązywania — ADR-021).
/// Nowy wzór = nowy rekord danych, nie zmiana kodu. Źródło: rozporządzenie w sprawie prowadzenia KPiR (załącznik i objaśnienia).
/// </summary>
public sealed partial record WzorKpir(string Wersja, string? StrukturaJpk, IReadOnlyList<PoleKpir> Pola)
{
    [GeneratedRegex("^[a-z][a-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex KodRegex();

    [GeneratedRegex("^[A-Z][A-Z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex PoleJpkRegex();

    /// <summary>Numery kolumn wzoru (rosnąco, bez powtórzeń).</summary>
    public IReadOnlyList<int> Kolumny => [.. Pola.Select(p => p.Kolumna).Distinct().Order()];

    public PoleKpir? Pole(string kod) => Pola.FirstOrDefault(p => p.Kod == kod);

    /// <summary>Spójność wzoru: unikalne kody, ciągła numeracja kolumn od 1, sumy tylko z pól kwotowych, unikalne mapowanie JPK.</summary>
    public Result Waliduj()
    {
        if (string.IsNullOrWhiteSpace(Wersja))
        {
            return Blad("Wzór KPiR musi mieć wersję.");
        }

        if (Pola is null || Pola.Count == 0)
        {
            return Blad("Wzór KPiR musi mieć pola.");
        }

        var kody = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pole in Pola)
        {
            if (pole is null || string.IsNullOrEmpty(pole.Kod) || !KodRegex().IsMatch(pole.Kod))
            {
                return Blad($"Niepoprawny kod pola: '{pole?.Kod}'.");
            }

            if (!kody.Add(pole.Kod))
            {
                return Blad($"Zduplikowany kod pola '{pole.Kod}'.");
            }

            if (pole.Kolumna < 1)
            {
                return Blad($"Pole '{pole.Kod}': numer kolumny musi być dodatni.");
            }
        }

        var kolumny = Kolumny;
        if (kolumny[0] != 1 || kolumny[^1] != kolumny.Count)
        {
            return Blad("Kolumny wzoru muszą być numerowane kolejno od 1 bez luk.");
        }

        if (Pola.Count(p => p.Rodzaj == RodzajPolaKpir.LiczbaPorzadkowa) != 1 || Pola.Count(p => p.Rodzaj == RodzajPolaKpir.Data) != 1)
        {
            return Blad("Wzór musi mieć dokładnie jedno pole liczby porządkowej i jedno pole daty zdarzenia.");
        }

        foreach (var pole in Pola)
        {
            var wynik = WalidujPole(pole);
            if (wynik.IsFailure)
            {
                return wynik;
            }
        }

        if (Pola.Any(p => p.PustyGdyIdentyfikator) && !Pola.Any(p => p.Rodzaj == RodzajPolaKpir.IdentyfikatorPodatkowy))
        {
            return Blad("Reguła „pusty gdy podano identyfikator” wymaga pola identyfikatora podatkowego.");
        }

        return WalidujJpk();
    }

    private Result WalidujPole(PoleKpir pole)
    {
        if (pole.Rodzaj != RodzajPolaKpir.Kwota && (pole.Sumowanie != SumowaniePolaKpir.Brak || pole.SumaZ is { Count: > 0 }))
        {
            return Blad($"Pole '{pole.Kod}': sumowanie i suma dotyczą tylko pól kwotowych.");
        }

        if (pole.SumaZ is not { Count: > 0 } skladniki)
        {
            return Result.Success();
        }

        foreach (var kod in skladniki)
        {
            var skladnik = Pole(kod);
            if (skladnik is null || kod == pole.Kod || skladnik.Rodzaj != RodzajPolaKpir.Kwota || skladnik.SumaZ is { Count: > 0 })
            {
                return Blad($"Pole '{pole.Kod}': składnik sumy '{kod}' musi być innym, niewyliczanym polem kwotowym.");
            }
        }

        return skladniki.Distinct(StringComparer.Ordinal).Count() == skladniki.Count
            ? Result.Success()
            : Blad($"Pole '{pole.Kod}': powtórzony składnik sumy.");
    }

    private Result WalidujJpk()
    {
        var jpk = Pola.SelectMany(p => p.PolaJpk ?? []).ToList();
        if (StrukturaJpk is null)
        {
            return jpk.Count == 0 ? Result.Success() : Blad("Mapowanie na pola JPK wymaga wskazania struktury JPK.");
        }

        if (jpk.Any(j => !PoleJpkRegex().IsMatch(j)))
        {
            return Blad("Niepoprawna nazwa pola JPK.");
        }

        return jpk.Distinct(StringComparer.Ordinal).Count() == jpk.Count ? Result.Success() : Blad("Pole JPK przypisane do więcej niż jednego pola wzoru.");
    }

    private static Result Blad(string komunikat) => Error.Validation("kpir.wzor_niepoprawny", komunikat);
}
