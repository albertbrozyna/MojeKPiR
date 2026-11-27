using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Identyfikatory;

/// <summary>NIP: 10 cyfr z sumą kontrolną (wagi 6,5,7,2,3,4,5,6,7 mod 11).</summary>
public readonly record struct Nip
{
    private static readonly int[] Wagi = [6, 5, 7, 2, 3, 4, 5, 6, 7];

    private Nip(string value) => Value = value;

    public string Value { get; }

    public static Result<Nip> Create(string? input)
    {
        var normalized = Normalize(input);
        if (normalized.Length != 10 || !normalized.All(char.IsAsciiDigit))
        {
            return Error.Validation("nip.format", "NIP musi składać się z 10 cyfr.");
        }

        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            sum += (normalized[i] - '0') * Wagi[i];
        }

        var control = sum % 11;
        if (control == 10 || control != normalized[9] - '0')
        {
            return Error.Validation("nip.suma", "Niepoprawna suma kontrolna NIP.");
        }

        return new Nip(normalized);
    }

    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var s = input.Trim().ToUpperInvariant();
        if (s.StartsWith("PL", StringComparison.Ordinal))
        {
            s = s[2..];
        }

        return new string(s.Where(c => c is not ('-' or ' ')).ToArray());
    }

    public string Formatowany() => $"{Value[..3]}-{Value[3..6]}-{Value[6..8]}-{Value[8..]}";

    public override string ToString() => Value;
}
