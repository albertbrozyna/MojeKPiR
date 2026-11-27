using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Procenty;

/// <summary>Procent z zakresu 0–100 (decimal).</summary>
public readonly record struct Procent
{
    private Procent(decimal value) => Value = value;

    public decimal Value { get; }

    public static Result<Procent> Create(decimal value) =>
        value is < 0m or > 100m
            ? Error.Validation("procent.zakres", "Procent musi mieścić się w zakresie 0–100.")
            : new Procent(value);

    /// <summary>Część ułamkowa (np. 23 → 0,23).</summary>
    public decimal Ulamek => Value / 100m;

    public override string ToString() => $"{Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}%";
}
