namespace MojeKpir.Domain.SharedKernel.Results;

/// <summary>Nie-generyczny widok wyniku (dla behaviors: logowanie, UoW).</summary>
public interface IOperationResult
{
    bool IsSuccess { get; }

    bool IsFailure { get; }

    Error Error { get; }
}
