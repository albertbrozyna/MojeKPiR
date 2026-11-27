using System.Collections.Frozen;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Identyfikatory;

/// <summary>Numer VAT UE: prefiks kraju UE + część krajowa (format ogólny; szczegóły per kraj weryfikuje VIES).</summary>
public readonly record struct NumerVatUe
{
    // Prefiksy VIES (EL dla Grecji, XI dla Irlandii Płn.). Przynależność do UE jest daną zmienną w czasie — reguły 03a.
    private static readonly FrozenSet<string> Prefiksy = new[]
    {
        "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "EL", "ES", "FI", "FR", "HR", "HU", "IE", "IT",
        "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK", "XI",
    }.ToFrozenSet();

    private NumerVatUe(string value) => Value = value;

    public string Value { get; }

    public string Prefiks => Value[..2];

    public static Result<NumerVatUe> Create(string? input)
    {
        var s = new string((input ?? string.Empty).Where(c => c is not (' ' or '-' or '.')).ToArray()).ToUpperInvariant();
        if (s.Length is < 4 or > 14 || !Prefiksy.Contains(s[..2]) || !s[2..].All(char.IsAsciiLetterOrDigit))
        {
            return Error.Validation("vat-ue.format", "Niepoprawny numer VAT UE.");
        }

        return new NumerVatUe(s);
    }

    public override string ToString() => Value;
}
