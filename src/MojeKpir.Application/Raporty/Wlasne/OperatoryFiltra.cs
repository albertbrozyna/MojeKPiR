namespace MojeKpir.Application.Raporty;

/// <summary>Operator filtra: ile wartości przyjmuje i jak porównuje. Wartości są już sparsowane do typu pola; pusty wiersz spełnia tylko „puste” i „różne”.</summary>
public sealed record OperatorFiltra(string Kod, int MinWartosci, int MaksWartosci, Func<object?, IReadOnlyList<object>, bool> Spelnia)
{
    /// <summary>Czy wartość można podać przy uruchomieniu (parametr przyjmuje jedną wartość; przedział to dwa parametry).</summary>
    public bool MoznaPytac => MaksWartosci > 0 && Kod != OperatoryFiltra.JednoZ;
}

/// <summary>Zamknięta lista operatorów według typu pola — jedyne porównania dostępne w raportach użytkownika.</summary>
public static class OperatoryFiltra
{
    public const int MaksWartosci = 50;
    public const string Miedzy = "miedzy";
    public const string JednoZ = "jedno_z";

    private static readonly OperatorFiltra Rowne = new("rowne", 1, 1, (w, v) => Porownaj(w, v[0]) == 0);
    private static readonly OperatorFiltra Rozne = new("rozne", 1, 1, (w, v) => Porownaj(w, v[0]) != 0);
    private static readonly OperatorFiltra Puste = new("puste", 0, 0, (w, _) => w is null or "");
    private static readonly OperatorFiltra Niepuste = new("niepuste", 0, 0, (w, _) => w is not (null or ""));

    private static readonly IReadOnlyList<OperatorFiltra> Tekstowe =
    [
        Rowne, Rozne,
        new("zawiera", 1, 1, (w, v) => w is string s && s.Contains((string)v[0], StringComparison.OrdinalIgnoreCase)),
        new("zaczyna", 1, 1, (w, v) => w is string s && s.StartsWith((string)v[0], StringComparison.OrdinalIgnoreCase)),
        new(JednoZ, 1, MaksWartosci, (w, v) => v.Any(x => Porownaj(w, x) == 0)),
        Puste, Niepuste,
    ];

    private static readonly IReadOnlyList<OperatorFiltra> Porzadkowe =
    [
        Rowne, Rozne,
        new("wieksze", 1, 1, (w, v) => Porownaj(w, v[0]) > 0),
        new("nie_mniejsze", 1, 1, (w, v) => Porownaj(w, v[0]) >= 0),
        new("mniejsze", 1, 1, (w, v) => Porownaj(w, v[0]) < 0),
        new("nie_wieksze", 1, 1, (w, v) => Porownaj(w, v[0]) <= 0),
        new(Miedzy, 2, 2, (w, v) => Porownaj(w, v[0]) >= 0 && Porownaj(w, v[1]) <= 0),
        Puste, Niepuste,
    ];

    private static readonly IReadOnlyList<OperatorFiltra> Logiczne = [Rowne];

    public static IReadOnlyList<OperatorFiltra> Dla(ReportColumnType typ) => typ switch
    {
        ReportColumnType.Text => Tekstowe,
        ReportColumnType.Bool => Logiczne,
        _ => Porzadkowe,
    };

    /// <summary>Wartość w postaci do porównań: każda liczba jako <c>decimal</c>.</summary>
    public static object? Normalizuj(object? wartosc) => wartosc switch
    {
        int i => (decimal)i,
        long l => (decimal)l,
        _ => wartosc,
    };

    /// <summary>Wynik porównania albo <c>null</c>, gdy wiersz nie ma wartości (wtedy nierówności nie są spełnione).</summary>
    private static int? Porownaj(object? wiersz, object wartosc) => (Normalizuj(wiersz), Normalizuj(wartosc)) switch
    {
        (string a, string b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase),
        (decimal a, decimal b) => a.CompareTo(b),
        (DateOnly a, DateOnly b) => a.CompareTo(b),
        (bool a, bool b) => a.CompareTo(b),
        _ => null,
    };
}
