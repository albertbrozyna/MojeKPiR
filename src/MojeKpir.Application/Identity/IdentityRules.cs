using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Identity;

internal static class IdentityRules
{
    public const int MaxEmailLength = 254;

    public static IRuleBuilderOptions<T, string?> ValidEmail<T>(this IRuleBuilder<T, string?> rule) =>
        rule.NotEmpty().MaximumLength(MaxEmailLength).EmailAddress().WithMessage("Niepoprawny adres e-mail.");

    public static IRuleBuilderOptionsConditions<T, string?> ValidNewPassword<T>(this IRuleBuilder<T, string?> rule, IOptions<IdentityOptions> options) =>
        rule.Custom((value, context) =>
        {
            var result = PolitykaHasla.Waliduj(value, options.Value.MinPasswordLength);
            if (result.IsFailure)
            {
                context.AddFailure(result.Error.Message);
            }
        });

    public static IRuleBuilderOptions<T, string?> Required<T>(this IRuleBuilder<T, string?> rule, int max = 4096) =>
        rule.NotEmpty().MaximumLength(max);
}
