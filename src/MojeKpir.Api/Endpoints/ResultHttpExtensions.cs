using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Api.Endpoints;

/// <summary>Mapowanie <see cref="Result"/> na HTTP zgodnie z ADR-010.</summary>
public static class ResultHttpExtensions
{
    public static IResult ToHttpResult(this Result result, int successStatus = StatusCodes.Status204NoContent) =>
        result.IsSuccess ? Results.StatusCode(successStatus) : result.Error.ToProblem();

    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult>? onSuccess = null) =>
        result.IsSuccess ? (onSuccess?.Invoke(result.Value) ?? Results.Ok(result.Value)) : result.Error.ToProblem();

    public static IResult ToCreatedResult<T>(this Result<T> result, Func<T, string> location) =>
        result.IsSuccess ? Results.Created(location(result.Value), result.Value) : result.Error.ToProblem();

    public static int ToStatusCode(this ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.BusinessRule => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status500InternalServerError,
    };

    public static IResult ToProblem(this Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        // Tytuł jest tłumaczony przy zapisie odpowiedzi (język żądania, ADR-064); kod i pola maszynowe bez zmian.
        return new Tlumaczenia.LocalizedProblem(error, error.Type.ToStatusCode());
    }
}
