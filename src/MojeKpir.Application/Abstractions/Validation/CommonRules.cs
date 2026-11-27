using FluentValidation;
using MojeKpir.Domain.SharedKernel.Identyfikatory;

namespace MojeKpir.Application.Abstractions.Validation;

/// <summary>Wspólne reguły FluentValidation oparte na value objects z SharedKernel.</summary>
public static class CommonRules
{
    public static IRuleBuilderOptions<T, string?> MustBeValidNip<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(v => Nip.Create(v).IsSuccess).WithMessage("Niepoprawny NIP.");

    public static IRuleBuilderOptions<T, string?> MustBeValidIban<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(v => Iban.Create(v).IsSuccess).WithMessage("Niepoprawny numer rachunku.");

    public static IRuleBuilderOptions<T, string?> MustBeValidRegon<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(v => Regon.Create(v).IsSuccess).WithMessage("Niepoprawny REGON.");

    /// <summary>Maksymalna długość z jednolitym komunikatem; null jest dopuszczalny (łącz z NotEmpty, gdy wymagane).</summary>
    public static IRuleBuilderOptions<T, string?> MaxLengthSafe<T>(this IRuleBuilder<T, string?> rule, int max) =>
        rule.MaximumLength(max).WithMessage($"Maksymalnie {max} znaków.");
}
