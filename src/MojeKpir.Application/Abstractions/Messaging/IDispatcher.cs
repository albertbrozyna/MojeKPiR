namespace MojeKpir.Application.Abstractions.Messaging;

/// <summary>Jedyna droga wywołania handlera — zawsze przez pipeline behaviors.</summary>
public interface IDispatcher
{
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);
}
