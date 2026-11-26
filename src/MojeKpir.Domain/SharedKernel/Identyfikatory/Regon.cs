using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Identyfikatory;

/// <summary>REGON: 9 lub 14 cyfr z sumą kontrolną.</summary>
public readonly record struct Regon
{
    private static readonly int[] Wagi9 = [8, 9, 2, 3, 4, 5, 6, 7];
    private static readonly int[] Wagi14 = [2, 4, 8, 5, 0, 9, 7, 3, 6, 1, 2, 4, 8];

    private Regon(string value) => Value = value;

    public string Value { get; }

    public static Result<Regon> Create(string? input)
    {
        var s = new string((input ?? string.Empty).Where(c => c is not ('-' or ' ')).ToArray());
        if ((s.Length != 9 && s.Length != 14) || !s.All(char.IsAsciiDigit))
        {
            return Error.Validation("regon.format", "REGON musi składać się z 9 lub 14 cyfr.");
        }

        if (!CheckDigitOk(s[..9], Wagi9) || (s.Length == 14 && !CheckDigitOk(s, Wagi14)))
        {
            return Error.Validation("regon.suma", "Niepoprawna suma kontrolna REGON.");
        }

        return new Regon(s);
    }

    private static bool CheckDigitOk(string digits, int[] weights)
    {
        var sum = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            sum += (digits[i] - '0') * weights[i];
        }

        var control = sum % 11 % 10;
        return control == digits[weights.Length] - '0';
    }

    public override string ToString() => Value;
}
