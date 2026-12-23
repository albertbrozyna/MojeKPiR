namespace MojeKpir.Domain.Kalendarz;

public sealed record DzienStaly(int Miesiac, int Dzien);

/// <summary>Dni ustawowo wolne od pracy (<c>kalendarz.dni_wolne</c>): stałe daty i dni liczone od Wielkanocy.</summary>
public sealed record DniUstawowoWolne(IReadOnlyList<DzienStaly> Stale, IReadOnlyList<int> DniPoWielkanocy)
{
    public IReadOnlyCollection<DateOnly> Dla(int rok)
    {
        var wielkanoc = Wielkanoc(rok);
        return [.. Stale.Select(d => new DateOnly(rok, d.Miesiac, d.Dzien)), .. DniPoWielkanocy.Select(wielkanoc.AddDays)];
    }

    /// <summary>Niedziela wielkanocna w kalendarzu gregoriańskim (algorytm Meeusa/Jonesa/Butchera).</summary>
    public static DateOnly Wielkanoc(int rok)
    {
        var a = rok % 19;
        var b = rok / 100;
        var c = rok % 100;
        var h = ((19 * a) + b - (b / 4) - ((b - ((b + 8) / 25) + 1) / 3) + 15) % 30;
        var l = (32 + (2 * (b % 4)) + (2 * (c / 4)) - h - (c % 4)) % 7;
        var m = (a + (11 * h) + (22 * l)) / 451;
        var n = h + l - (7 * m) + 114;
        return new DateOnly(rok, n / 31, (n % 31) + 1);
    }
}
