using System.Collections.Frozen;
using System.Numerics;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Identyfikatory;

/// <summary>IBAN (ISO 13616): długość per kraj EOG + mod-97. Dla PL dostępny widok <see cref="Nrb"/>.</summary>
public readonly record struct Iban
{
    // Długości IBAN krajów EOG (standard ISO 13616).
    private static readonly FrozenDictionary<string, int> Dlugosci = new Dictionary<string, int>
    {
        ["AT"] = 20,
        ["BE"] = 16,
        ["BG"] = 22,
        ["HR"] = 21,
        ["CY"] = 28,
        ["CZ"] = 24,
        ["DK"] = 18,
        ["EE"] = 20,
        ["FI"] = 18,
        ["FR"] = 27,
        ["DE"] = 22,
        ["GR"] = 27,
        ["HU"] = 28,
        ["IS"] = 26,
        ["IE"] = 22,
        ["IT"] = 27,
        ["LV"] = 21,
        ["LI"] = 21,
        ["LT"] = 20,
        ["LU"] = 20,
        ["MT"] = 31,
        ["NL"] = 18,
        ["NO"] = 15,
        ["PL"] = 28,
        ["PT"] = 25,
        ["RO"] = 24,
        ["SK"] = 24,
        ["SI"] = 19,
        ["ES"] = 24,
        ["SE"] = 24,
        ["CH"] = 21,
        ["GB"] = 22,
    }.ToFrozenDictionary();

    private Iban(string value) => Value = value;

    public string Value { get; }

    public string KodKraju => Value[..2];

    /// <summary>26 cyfr NRB dla rachunków polskich; null dla innych krajów.</summary>
    public string? Nrb => KodKraju == "PL" ? Value[2..] : null;

    public static Result<Iban> Create(string? input)
    {
        var s = new string((input ?? string.Empty).Where(c => c is not (' ' or '-')).ToArray()).ToUpperInvariant();
        if (s.Length < 5 || !s.All(char.IsAsciiLetterOrDigit))
        {
            return Error.Validation("iban.format", "Niepoprawny format IBAN.");
        }

        // Rachunek polski podany jako 26 cyfr (NRB) — dopisujemy PL.
        if (s.Length == 26 && s.All(char.IsAsciiDigit))
        {
            s = "PL" + s;
        }

        if (!char.IsAsciiLetter(s[0]) || !char.IsAsciiLetter(s[1]) || !char.IsAsciiDigit(s[2]) || !char.IsAsciiDigit(s[3])
            || !Dlugosci.TryGetValue(s[..2], out var length) || s.Length != length)
        {
            return Error.Validation("iban.dlugosc", "Niepoprawna długość lub kraj IBAN.");
        }

        return Mod97(s) == 1 ? new Iban(s) : Error.Validation("iban.suma", "Niepoprawna suma kontrolna IBAN.");
    }

    /// <summary>Wersja do logów: tylko kraj i ostatnie 4 znaki.</summary>
    public string Maskowany() => $"{Value[..2]}**…{Value[^4..]}";

    public override string ToString() => Value;

    private static int Mod97(string iban)
    {
        var rearranged = iban[4..] + iban[..4];
        var digits = new System.Text.StringBuilder();
        foreach (var c in rearranged)
        {
            digits.Append(char.IsAsciiDigit(c) ? c.ToString() : (c - 'A' + 10).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return (int)(BigInteger.Parse(digits.ToString(), System.Globalization.CultureInfo.InvariantCulture) % 97);
    }
}
