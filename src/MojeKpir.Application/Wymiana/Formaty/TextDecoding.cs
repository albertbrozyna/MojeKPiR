using System.Text;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Wymiana.Formaty;

/// <summary>
/// Dekodowanie tekstu pliku z wykrywaniem kodowania: BOM (UTF-8/UTF-16) → poprawny UTF-8 → Windows-1250 (typowe polskie pliki sprzed UTF-8).
/// Kodowanie jawne jest egzekwowane (UTF-8 ścisłe — niepoprawne bajty to błąd, nie ciche zastąpienie).
/// </summary>
public static class TextDecoding
{
    public static Result<string> Decode(ReadOnlySpan<byte> bytes, string encoding)
    {
        ArgumentException.ThrowIfNullOrEmpty(encoding);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return DecodeUtf8(bytes[3..]);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return DecodeUtf16(bytes[2..], bigEndian: false);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return DecodeUtf16(bytes[2..], bigEndian: true);
        }

        switch (encoding.ToLowerInvariant())
        {
            case "utf-8":
                return DecodeUtf8(bytes);
            case "auto":
                var utf8 = DecodeUtf8(bytes);
                return utf8.IsSuccess ? utf8 : Legacy("windows-1250", bytes);
            default:
                return Legacy(encoding, bytes);
        }
    }

    /// <summary>Nazwa wykrytego kodowania (do pokazania użytkownikowi w kroku mapowania).</summary>
    public static string Detect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return "utf-8";
        }

        if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
        {
            return "utf-16";
        }

        return DecodeUtf8(bytes).IsSuccess ? "utf-8" : "windows-1250";
    }

    private static Result<string> DecodeUtf8(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (ArgumentException)
        {
            return Error.Validation("wymiana.kodowanie", "Plik nie jest poprawnym UTF-8 — wybierz kodowanie windows-1250 lub iso-8859-2.");
        }
    }

    private static Result<string> DecodeUtf16(ReadOnlySpan<byte> bytes, bool bigEndian)
    {
        try
        {
            return new UnicodeEncoding(bigEndian, false, true).GetString(bytes);
        }
        catch (ArgumentException)
        {
            return Error.Validation("wymiana.kodowanie", "Plik nie jest poprawnym UTF-16.");
        }
    }

    private static Result<string> Legacy(string name, ReadOnlySpan<byte> bytes)
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(name);
        return encoding is null
            ? Error.Validation("wymiana.kodowanie", $"Nieobsługiwane kodowanie „{name}”.")
            : encoding.GetString(bytes);
    }
}
