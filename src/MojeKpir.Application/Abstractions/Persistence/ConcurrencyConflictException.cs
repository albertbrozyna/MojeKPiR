namespace MojeKpir.Application.Abstractions.Persistence;

/// <summary>Rzucany przez <see cref="IUnitOfWork.CommitAsync"/>, gdy zapis koliduje z równoległą zmianą (token xmin).</summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException()
        : base("Rekord został zmieniony przez inny proces.")
    {
    }

    public ConcurrencyConflictException(string message)
        : base(message)
    {
    }

    public ConcurrencyConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
