namespace MojeKpir.Domain.SharedKernel.Results;

/// <summary>Pozwala generycznym behaviors zwrócić porażkę bez refleksji.</summary>
public interface IResultFactory<out TSelf>
    where TSelf : IResultFactory<TSelf>
{
    static abstract TSelf Failure(Error error);
}
