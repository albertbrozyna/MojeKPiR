using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Procenty;

/// <summary>Procent odliczenia (VAT/koszty): pełne, połowa, brak lub inny (np. prewspółczynnik — ograniczają go reguły).</summary>
public readonly record struct ProcentOdliczenia
{
    private ProcentOdliczenia(Procent procent) => Procent = procent;

    public Procent Procent { get; }

    public static ProcentOdliczenia Pelne => new(Procent.Create(100m).Value);

    public static ProcentOdliczenia Polowa => new(Procent.Create(50m).Value);

    public static ProcentOdliczenia Brak => new(Procent.Create(0m).Value);

    public static Result<ProcentOdliczenia> Inny(decimal value) =>
        Procent.Create(value).Map(p => new ProcentOdliczenia(p));

    public override string ToString() => Procent.ToString();
}
