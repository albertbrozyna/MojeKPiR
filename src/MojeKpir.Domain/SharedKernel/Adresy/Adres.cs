using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Adresy;

/// <summary>Adres; dla PL wymagany kod pocztowy NN-NNN i miejscowość, dla zagranicy wystarczą linie adresu.</summary>
public sealed record Adres
{
    private Adres()
    {
    }

    public string? Ulica { get; private init; }

    public string? NrBudynku { get; private init; }

    public string? NrLokalu { get; private init; }

    public string? KodPocztowy { get; private init; }

    public string? Miejscowosc { get; private init; }

    public KodKraju Kraj { get; private init; }

    public static Result<Adres> Create(
        string? ulica,
        string? nrBudynku,
        string? nrLokalu,
        string? kodPocztowy,
        string? miejscowosc,
        KodKraju kraj)
    {
        var details = new Dictionary<string, string[]>();
        var kod = Trim(kodPocztowy);
        var miasto = Trim(miejscowosc);

        if (miasto is null)
        {
            details[nameof(Miejscowosc)] = ["Miejscowość jest wymagana."];
        }

        if (kraj == KodKraju.PL)
        {
            if (kod is null || !CzyKodPl(kod))
            {
                details[nameof(KodPocztowy)] = ["Kod pocztowy musi mieć format NN-NNN."];
            }

            if (Trim(nrBudynku) is null)
            {
                details[nameof(NrBudynku)] = ["Numer budynku jest wymagany."];
            }
        }
        else if (Trim(ulica) is null)
        {
            details[nameof(Ulica)] = ["Linia adresu jest wymagana."];
        }

        if (details.Count > 0)
        {
            return Error.Validation("adres.niepoprawny", "Adres jest niepoprawny.", details);
        }

        return new Adres
        {
            Ulica = Trim(ulica),
            NrBudynku = Trim(nrBudynku),
            NrLokalu = Trim(nrLokalu),
            KodPocztowy = kod,
            Miejscowosc = miasto,
            Kraj = kraj,
        };
    }

    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static bool CzyKodPl(string k) =>
        k.Length == 6 && k[2] == '-' && k.Where((_, i) => i != 2).All(char.IsAsciiDigit);
}
