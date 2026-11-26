using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Abstractions.Messaging.Behaviors;

/// <summary>Transakcja wokół komendy: commit po sukcesie, rollback po porażce lub wyjątku. Nie dotyczy zapytań.</summary>
[PipelineOrder(600)]
public sealed class UnitOfWorkBehavior<TRequest, TResponse>(IUnitOfWork unitOfWork)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>, IBaseCommand
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        await unitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
        TResponse response;
        try
        {
            response = await next().ConfigureAwait(false);
        }
        catch
        {
            await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        if (response is IOperationResult { IsFailure: true })
        {
            await unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return response;
    }
}
