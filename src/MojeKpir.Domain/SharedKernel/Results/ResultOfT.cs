namespace MojeKpir.Domain.SharedKernel.Results;

public readonly record struct Result<T> : IOperationResult, IResultFactory<Result<T>>
{
    private readonly T? _value;
    private readonly Error? _error;

    private Result(T? value, Error? error)
    {
        _value = value;
        _error = error;
    }

    public bool IsSuccess => _error is null || _error == Error.None;

    public bool IsFailure => !IsSuccess;

    public Error Error => _error ?? Error.None;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Nie można odczytać wartości porażki ({Error.Code}).");

    public static Result<T> Success(T value) => new(value, null);

    public static Result<T> Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error == Error.None)
        {
            throw new ArgumentException("Porażka wymaga błędu innego niż Error.None.", nameof(error));
        }

        return new Result<T>(default, error);
    }

    public static implicit operator Result<T>(T value) => Success(value);

    public static implicit operator Result<T>(Error error) => Failure(error);
}
