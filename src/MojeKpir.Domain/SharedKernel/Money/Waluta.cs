using System.Collections.Frozen;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Money;

/// <summary>Kod waluty ISO 4217 z liczbą miejsc dziesiętnych (tabela kodów to standard, nie przepis podatkowy).</summary>
public readonly record struct Waluta
{
    // Źródło: ISO 4217 (liczba miejsc dziesiętnych jednostki podstawowej).
    private static readonly FrozenDictionary<string, int> Znane = new Dictionary<string, int>
    {
        ["PLN"] = 2,
        ["EUR"] = 2,
        ["USD"] = 2,
        ["GBP"] = 2,
        ["CHF"] = 2,
        ["CZK"] = 2,
        ["SEK"] = 2,
        ["NOK"] = 2,
        ["DKK"] = 2,
        ["HUF"] = 2,
        ["RON"] = 2,
        ["BGN"] = 2,
        ["CAD"] = 2,
        ["AUD"] = 2,
        ["CNY"] = 2,
        ["UAH"] = 2,
        ["JPY"] = 0,
    }.ToFrozenDictionary();

    private readonly string? _kod;

    private Waluta(string kod) => _kod = kod;

    public static Waluta PLN { get; } = new("PLN");

    public static Waluta EUR { get; } = new("EUR");

    public string Kod => _kod ?? "PLN";

    public int MiejscaDziesietne => Znane[Kod];

    public static Result<Waluta> Create(string? kod)
    {
        var normalized = kod?.Trim().ToUpperInvariant();
        if (normalized is null || normalized.Length != 3 || !Znane.ContainsKey(normalized))
        {
            return Error.Validation("waluta.nieznana", "Nieobsługiwany kod waluty.");
        }

        return new Waluta(normalized);
    }

    public override string ToString() => Kod;
}
