using FluentValidation;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Abstractions.Messaging.Behaviors;

/// <summary>Uruchamia wszystkie <see cref="IValidator{T}"/>; porażka walidacji nie woła handlera.</summary>
[PipelineOrder(300)]
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators, ITranslator translator)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var validatorArray = validators.ToArray();
        if (validatorArray.Length == 0)
        {
            return await next().ConfigureAwait(false);
        }

        var context = new ValidationContext<TRequest>(request);
        var failures = new List<FluentValidation.Results.ValidationFailure>();
        foreach (var validator in validatorArray)
        {
            var result = await validator.ValidateAsync(context, cancellationToken).ConfigureAwait(false);
            failures.AddRange(result.Errors);
        }

        if (failures.Count == 0)
        {
            return await next().ConfigureAwait(false);
        }

        var details = failures
            .GroupBy(f => f.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(f => Localize(f, translator)).Distinct().ToArray());

        return TResponse.Failure(Error.Validation("validation.failed", "Dane wejściowe są niepoprawne.", details));
    }

    /// <summary>Komunikat będący kluczem tłumaczenia (np. <c>validation.xyz</c>) jest tłumaczony z placeholderami walidatora; zwykły tekst bez zmian.</summary>
    private static string Localize(FluentValidation.Results.ValidationFailure failure, ITranslator translator)
    {
        var message = failure.ErrorMessage;
        if (string.IsNullOrEmpty(message) || !message.Contains('.', StringComparison.Ordinal) || message.Contains(' ', StringComparison.Ordinal) || !translator.Has(message))
        {
            return message;
        }

        var args = failure.FormattedMessagePlaceholderValues?.ToDictionary(p => p.Key, p => (object?)p.Value, StringComparer.Ordinal)
            ?? new Dictionary<string, object?>();
        return translator.T(message, args);
    }
}
