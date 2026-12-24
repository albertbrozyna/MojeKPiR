using System.Globalization;
using System.Text;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Identyfikatory;

/// <summary>
/// Numer faktury w KSeF: <c>NIP sprzedawcy-RRRRMMDD-12 znaków szesnastkowych-suma CRC-8</c> (35 znaków; CRC-8: wielomian 0x07, wartość początkowa 0x00,
/// z pierwszych 32 znaków). Źródło: dokumentacja KSeF 2.0, <c>faktury/numer-ksef.md</c>, 2026-12-23 (V-06, ADR-090).
/// </summary>
public readonly record struct NumerKsef
{
    public const int Dlugosc = 35;

    private const int DlugoscDanych = 32;

    private NumerKsef(string value) => Value = value;

    public string Value { get; }

    public string NipSprzedawcy => Value[..10];

    /// <summary>Dzień przyjęcia faktury przez KSeF.</summary>
    public DateOnly DataPrzyjecia => Data(Value)!.Value;

    public static Result<NumerKsef> Create(string? input)
    {
        var s = (input ?? string.Empty).Trim();
        if (s.Length != Dlugosc || s[10] != '-' || s[19] != '-' || s[DlugoscDanych] != '-' || !s[..10].All(char.IsAsciiDigit) || Data(s) is null
            || !s[20..DlugoscDanych].All(char.IsAsciiHexDigitUpper) || !s[33..].All(char.IsAsciiHexDigitUpper))
        {
            return Error.Validation("ksef.numer_format", "Numer KSeF ma postać NIP-RRRRMMDD-XXXXXXXXXXXX-XX (35 znaków).");
        }

        return Suma(s[..DlugoscDanych]) == s[33..]
            ? new NumerKsef(s)
            : Error.Validation("ksef.numer_suma", "Niepoprawna suma kontrolna numeru KSeF — sprawdź, czy numer przepisano bez pomyłki.");
    }

    /// <summary>Suma kontrolna części danych (32 znaki) w zapisie szesnastkowym.</summary>
    public static string Suma(string dane)
    {
        ArgumentNullException.ThrowIfNull(dane);
        byte crc = 0;
        foreach (var b in Encoding.UTF8.GetBytes(dane))
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (byte)((crc & 0x80) != 0 ? (crc << 1) ^ 0x07 : crc << 1);
            }
        }

        return crc.ToString("X2", CultureInfo.InvariantCulture);
    }

    public override string ToString() => Value;

    private static DateOnly? Data(string s) => DateOnly.TryParseExact(s[11..19], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
