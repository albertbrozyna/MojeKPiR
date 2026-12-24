using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kalendarz;

public enum CzestotliwoscPowtarzania
{
    Brak = 0,
    Dziennie = 1,
    Tygodniowo = 2,
    Miesiecznie = 3,
    Rocznie = 4,
}

/// <summary>Co zrobić, gdy wypada dzień wolny (sobota, niedziela, dzień z <see cref="IDniWolneZrodlo"/>): zostawić, przesunąć na następny albo poprzedni dzień roboczy.</summary>
public enum PrzesuniecieNaDzienRoboczy
{
    Brak = 0,
    Nastepny = 1,
    Poprzedni = 2,
}

/// <summary>
/// Prosta reguła powtarzania (podzbiór RRULE, własna implementacja): częstotliwość, interwał, koniec (data albo liczba wystąpień).
/// N-te wystąpienie liczone jest od początku serii (bez dryfu: 31 stycznia + 1 miesiąc = 28/29 lutego, ale 31 marca + 0 → 31 marca).
/// </summary>
public sealed record Powtarzanie(CzestotliwoscPowtarzania Czestotliwosc, int Interwal = 1, DateOnly? Do = null, int? Liczba = null)
{
    public const int MaksInterwal = 366;
    public const int MaksLiczba = 5000;
    private const int MaksIteracji = 5000;

    public static Powtarzanie Brak { get; } = new(CzestotliwoscPowtarzania.Brak);

    public bool Cykliczny => Czestotliwosc != CzestotliwoscPowtarzania.Brak;

    public Result Waliduj(DateOnly start)
    {
        if (!Enum.IsDefined(Czestotliwosc))
        {
            return Error.Validation("kalendarz.powtarzanie", "Nieznana częstotliwość powtarzania.");
        }

        if (!Cykliczny)
        {
            return Result.Success();
        }

        if (Interwal is < 1 or > MaksInterwal)
        {
            return Error.Validation("kalendarz.powtarzanie", $"Interwał powtarzania: 1–{MaksInterwal}.");
        }

        if (Liczba is < 1 or > MaksLiczba)
        {
            return Error.Validation("kalendarz.powtarzanie", $"Liczba wystąpień: 1–{MaksLiczba}.");
        }

        if (Do is { } koniec && koniec < start)
        {
            return Error.Validation("kalendarz.powtarzanie", "Data końca powtarzania nie może być wcześniejsza niż początek.");
        }

        return Result.Success();
    }

    /// <summary>Wystąpienia (przed przesunięciem na dzień roboczy) w przedziale domkniętym <c>[od, do]</c>, rosnąco.</summary>
    public IEnumerable<DateOnly> Wystapienia(DateOnly start, DateOnly od, DateOnly @do)
    {
        if (@do < od)
        {
            yield break;
        }

        if (!Cykliczny)
        {
            if (start >= od && start <= @do)
            {
                yield return start;
            }

            yield break;
        }

        var licznik = 0;
        for (var n = PierwszyIndeks(start, od); licznik < MaksIteracji; n++, licznik++)
        {
            if (Liczba is { } maks && n >= maks)
            {
                yield break;
            }

            var data = N(start, n);
            if (data > @do || (Do is { } koniec && data > koniec))
            {
                yield break;
            }

            if (data >= od)
            {
                yield return data;
            }
        }
    }

    private DateOnly N(DateOnly start, long n) => Czestotliwosc switch
    {
        CzestotliwoscPowtarzania.Dziennie => start.AddDays((int)(n * Interwal)),
        CzestotliwoscPowtarzania.Tygodniowo => start.AddDays((int)(n * Interwal * 7)),
        CzestotliwoscPowtarzania.Miesiecznie => start.AddMonths((int)(n * Interwal)),
        CzestotliwoscPowtarzania.Rocznie => start.AddYears((int)(n * Interwal)),
        _ => start,
    };

    /// <summary>Dolna granica indeksu pierwszego wystąpienia nie wcześniejszego niż <paramref name="od"/> (z zapasem, by pominąć długi początek serii).</summary>
    private int PierwszyIndeks(DateOnly start, DateOnly od)
    {
        if (od <= start)
        {
            return 0;
        }

        var dni = od.DayNumber - start.DayNumber;
        var n = Czestotliwosc switch
        {
            CzestotliwoscPowtarzania.Dziennie => dni / Interwal,
            CzestotliwoscPowtarzania.Tygodniowo => dni / (7 * Interwal),
            CzestotliwoscPowtarzania.Miesiecznie => dni / (31 * Interwal),
            CzestotliwoscPowtarzania.Rocznie => dni / (366 * Interwal),
            _ => 0,
        };
        return Math.Max(0, n - 1);
    }
}

/// <summary>Dane o dniach wolnych od pracy (źródła przepisów: V-15 w BACKLOG — dane, nie kod). Soboty i niedziele są zawsze dniami wolnymi.</summary>
public interface IDniWolneZrodlo
{
    string Kod { get; }

    IReadOnlyCollection<DateOnly> DniWolne(int rok);
}

/// <summary>Przesuwanie dat na dzień roboczy (sobota/niedziela i dni wolne z podanego zbioru nie są roboczymi).</summary>
public static class DzienRoboczy
{
    private const int MaksPrzesuniecieDni = 31;

    public static bool Roboczy(DateOnly data, Func<DateOnly, bool> czyWolny) =>
        data.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !czyWolny(data);

    /// <summary>Dzień, w którym mija <paramref name="dni"/> dni roboczych liczonych od następnego dnia po <paramref name="data"/>.</summary>
    public static DateOnly Dodaj(DateOnly data, int dni, Func<DateOnly, bool> czyWolny)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dni);
        var wynik = data;
        for (var i = 0; i < dni; i++)
        {
            wynik = Przesun(wynik.AddDays(1), PrzesuniecieNaDzienRoboczy.Nastepny, czyWolny);
        }

        return wynik;
    }

    public static DateOnly Przesun(DateOnly data, PrzesuniecieNaDzienRoboczy kierunek, Func<DateOnly, bool> czyWolny)
    {
        if (kierunek == PrzesuniecieNaDzienRoboczy.Brak)
        {
            return data;
        }

        var krok = kierunek == PrzesuniecieNaDzienRoboczy.Nastepny ? 1 : -1;
        var wynik = data;
        for (var i = 0; i < MaksPrzesuniecieDni && !Roboczy(wynik, czyWolny); i++)
        {
            wynik = wynik.AddDays(krok);
        }

        return wynik;
    }
}
