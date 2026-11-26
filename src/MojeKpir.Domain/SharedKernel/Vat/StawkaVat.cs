using MojeKpir.Domain.SharedKernel.Procenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Vat;

/// <summary>Stawka VAT: rodzaj + opcjonalna wartość (tylko dla stawki procentowej). Obowiązujące stawki to dane (reguły 03a).</summary>
public readonly record struct StawkaVat
{
    private StawkaVat(RodzajStawkiVat rodzaj, Procent? wartosc)
    {
        Rodzaj = rodzaj;
        Wartosc = wartosc;
    }

    public RodzajStawkiVat Rodzaj { get; }

    public Procent? Wartosc { get; }

    public static Result<StawkaVat> Procentowa(decimal procent) =>
        Procent.Create(procent).Map(p => new StawkaVat(RodzajStawkiVat.Procentowa, p));

    public static Result<StawkaVat> Bezwartosciowa(RodzajStawkiVat rodzaj) =>
        rodzaj is RodzajStawkiVat.Procentowa || !Enum.IsDefined(rodzaj)
            ? Error.Validation("vat.rodzaj", "Stawka procentowa wymaga wartości; rodzaj nieznany.")
            : new StawkaVat(rodzaj, null);

    public override string ToString() => Wartosc is { } w ? w.ToString() : Rodzaj.ToString();
}
