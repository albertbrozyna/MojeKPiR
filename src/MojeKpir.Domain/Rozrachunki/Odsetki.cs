namespace MojeKpir.Domain.Rozrachunki;

/// <summary>Roczna stopa odsetek obowiązująca od danego dnia do dnia przed następną.</summary>
public sealed record StopaOdsetek(DateOnly Od, decimal Procent);

/// <summary>Odcinek opóźnienia ze stałą zaległością i stopą; oba dni wliczone.</summary>
public sealed record OkresOdsetek(DateOnly Od, DateOnly Do, int Dni, decimal Zaleglosc, decimal Procent, decimal Odsetki);

/// <summary>
/// Odsetki proste za opóźnienie: od dnia po terminie do dnia zapłaty włącznie (art. 7 ust. 1 ustawy o przeciwdziałaniu nadmiernym opóźnieniom, art. 481 k.c.), osobno dla każdej stopy
/// i zaległości. Rok ma 365 dni; odsetek od odsetek nie ma (art. 482 k.c.).
/// </summary>
public static class OdsetkiZaOpoznienie
{
    public const int DniRoku = 365;

    /// <summary>Odcinki opóźnienia od <paramref name="od"/> do <paramref name="do"/> z odsetkami zaokrąglonymi do grosza.</summary>
    /// <param name="kwota">Zaległość na początku, przed zapłatami.</param>
    /// <param name="zaplaty">Zapłaty (plus) i zwroty (minus); zapłata zmniejsza zaległość od następnego dnia.</param>
    /// <param name="stopy">Stopy pokrywające cały okres.</param>
    /// <param name="od">Pierwszy dzień opóźnienia.</param>
    /// <param name="do">Ostatni dzień liczenia.</param>
    public static IReadOnlyList<OkresOdsetek> Licz(
        decimal kwota, IReadOnlyCollection<(DateOnly Data, decimal Kwota)> zaplaty, IReadOnlyCollection<StopaOdsetek> stopy, DateOnly od, DateOnly @do)
    {
        ArgumentNullException.ThrowIfNull(zaplaty);
        ArgumentNullException.ThrowIfNull(stopy);
        if (od > @do)
        {
            return [];
        }

        var poczatki = zaplaty.Select(z => z.Data.AddDays(1)).Concat(stopy.Select(s => s.Od)).Where(d => d > od && d <= @do).Append(od).Distinct().Order().ToList();
        var okresy = new List<OkresOdsetek>();
        for (var i = 0; i < poczatki.Count; i++)
        {
            var poczatek = poczatki[i];
            var koniec = i + 1 < poczatki.Count ? poczatki[i + 1].AddDays(-1) : @do;
            var zaleglosc = kwota - zaplaty.Where(z => z.Data < poczatek).Sum(z => z.Kwota);
            if (zaleglosc <= 0m)
            {
                continue;
            }

            var procent = (stopy.Where(s => s.Od <= poczatek).MaxBy(s => s.Od) ?? throw new ArgumentException("Brak stopy na początek okresu.", nameof(stopy))).Procent;
            var dni = koniec.DayNumber - poczatek.DayNumber + 1;
            okresy.Add(new OkresOdsetek(poczatek, koniec, dni, zaleglosc, procent, decimal.Round(zaleglosc * procent * dni / (100m * DniRoku), 2, MidpointRounding.AwayFromZero)));
        }

        return okresy;
    }
}
