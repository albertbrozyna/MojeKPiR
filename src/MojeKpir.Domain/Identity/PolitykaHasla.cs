using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Identity;

/// <summary>
/// Reguły haseł niezależne od frameworka (ADR-014, OWASP ASVS V2.1): minimalna długość z konfiguracji,
/// górny limit nie niższy niż 64 znaki, brak reguł kompozycji, dowolne znaki Unicode.
/// </summary>
public static class PolitykaHasla
{
    public const int DomyslnaMinimalnaDlugosc = 12;

    public const int MaksymalnaDlugosc = 128;

    public static Result Waliduj(string? haslo, int minimalnaDlugosc = DomyslnaMinimalnaDlugosc)
    {
        if (string.IsNullOrEmpty(haslo))
        {
            return Error.Validation("haslo.puste", "Hasło jest wymagane.");
        }

        var dlugosc = new System.Globalization.StringInfo(haslo).LengthInTextElements;
        if (dlugosc < minimalnaDlugosc)
        {
            return Error.Validation("haslo.za_krotkie", $"Hasło musi mieć co najmniej {minimalnaDlugosc} znaków.").WithArgs(("min", minimalnaDlugosc));
        }

        if (dlugosc > MaksymalnaDlugosc)
        {
            return Error.Validation("haslo.za_dlugie", $"Hasło może mieć najwyżej {MaksymalnaDlugosc} znaków.").WithArgs(("max", MaksymalnaDlugosc));
        }

        return Result.Success();
    }
}
