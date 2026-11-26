using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Okresy;

/// <summary>Okres rozliczeniowy: miesiąc, kwartał albo rok kalendarzowy.</summary>
public readonly record struct OkresPodatkowy
{
    private OkresPodatkowy(RodzajOkresu rodzaj, int rok, int numer)
    {
        Rodzaj = rodzaj;
        Rok = rok;
        Numer = numer;
    }

    public RodzajOkresu Rodzaj { get; }

    public int Rok { get; }

    /// <summary>Numer miesiąca (1–12), kwartału (1–4) albo 1 dla roku.</summary>
    public int Numer { get; }

    public int? Miesiac => Rodzaj == RodzajOkresu.Miesiac ? Numer : null;

    public int? Kwartal => Rodzaj == RodzajOkresu.Kwartal ? Numer : null;

    public DateOnly Poczatek => Rodzaj switch
    {
        RodzajOkresu.Miesiac => new DateOnly(Rok, Numer, 1),
        RodzajOkresu.Kwartal => new DateOnly(Rok, ((Numer - 1) * 3) + 1, 1),
        _ => new DateOnly(Rok, 1, 1),
    };

    public DateOnly Koniec => Rodzaj switch
    {
        RodzajOkresu.Miesiac => Poczatek.AddMonths(1).AddDays(-1),
        RodzajOkresu.Kwartal => Poczatek.AddMonths(3).AddDays(-1),
        _ => new DateOnly(Rok, 12, 31),
    };

    public static Result<OkresPodatkowy> Miesieczny(int rok, int miesiac) =>
        RokOk(rok) && miesiac is >= 1 and <= 12
            ? new OkresPodatkowy(RodzajOkresu.Miesiac, rok, miesiac)
            : Blad();

    public static Result<OkresPodatkowy> Kwartalny(int rok, int kwartal) =>
        RokOk(rok) && kwartal is >= 1 and <= 4
            ? new OkresPodatkowy(RodzajOkresu.Kwartal, rok, kwartal)
            : Blad();

    public static Result<OkresPodatkowy> Roczny(int rok) =>
        RokOk(rok) ? new OkresPodatkowy(RodzajOkresu.Rok, rok, 1) : Blad();

    public static OkresPodatkowy Dla(DateOnly data, RodzajOkresu rodzaj) => rodzaj switch
    {
        RodzajOkresu.Miesiac => new OkresPodatkowy(rodzaj, data.Year, data.Month),
        RodzajOkresu.Kwartal => new OkresPodatkowy(rodzaj, data.Year, ((data.Month - 1) / 3) + 1),
        _ => new OkresPodatkowy(RodzajOkresu.Rok, data.Year, 1),
    };

    public bool Zawiera(DateOnly data) => data >= Poczatek && data <= Koniec;

    public OkresPodatkowy Nastepny() => Dla(Koniec.AddDays(1), Rodzaj);

    public OkresPodatkowy Poprzedni() => Dla(Poczatek.AddDays(-1), Rodzaj);

    /// <summary>Miesiące składowe okresu w kolejności chronologicznej.</summary>
    public IReadOnlyList<OkresPodatkowy> Miesiace()
    {
        var count = Rodzaj switch { RodzajOkresu.Miesiac => 1, RodzajOkresu.Kwartal => 3, _ => 12 };
        var start = Dla(Poczatek, RodzajOkresu.Miesiac);
        var list = new List<OkresPodatkowy>(count) { start };
        for (var i = 1; i < count; i++)
        {
            list.Add(list[^1].Nastepny());
        }

        return list;
    }

    public override string ToString() => Rodzaj switch
    {
        RodzajOkresu.Miesiac => $"{Rok:D4}-{Numer:D2}",
        RodzajOkresu.Kwartal => $"{Rok:D4}-Q{Numer}",
        _ => $"{Rok:D4}",
    };

    private static bool RokOk(int rok) => rok is >= 1900 and <= 2200;

    private static Error Blad() => Error.Validation("okres.niepoprawny", "Niepoprawny okres rozliczeniowy.");
}
