namespace MojeKpir.Domain.SharedKernel.Results;

public readonly record struct Result : IOperationResult, IResultFactory<Result>
{
    private readonly Error? _error;

    private Result(Error? error) => _error = error;

    public bool IsSuccess => _error is null || _error == Error.None;

    public bool IsFailure => !IsSuccess;

    public Error Error => _error ?? Error.None;

    public static Result Success() => new(null);

    public static Result Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error == Error.None)
        {
            throw new ArgumentException("Porażka wymaga błędu innego niż Error.None.", nameof(error));
        }

        return new Result(error);
    }

    public static implicit operator Result(Error error) => Failure(error);

    /// <summary>Pierwsza porażka z listy albo sukces.</summary>
    public static Result Combine(params Result[] results)
    {
        ArgumentNullException.ThrowIfNull(results);
        foreach (var result in results)
        {
            if (result.IsFailure)
            {
                return result;
            }
        }

        return Success();
    }
}
