using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Abstractions.Messaging.Behaviors;

/// <summary>Transakcja wokół komendy: commit po sukcesie, rollback po porażce lub wyjątku. Nie dotyczy zapytań.</summary>
[PipelineOrder(600)]
public sealed class UnitOfWorkBehavior<TRequest, TResponse>(IUnitOfWork unitOfWork)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>, IBaseCommand
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool CommitsOnFailure = Attribute.IsDefined(typeof(TRequest), typeof(CommitOnFailureAttribute), inherit: false);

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

        if (response is IOperationResult { IsFailure: true } && !CommitsOnFailure)
        {
            await unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return response;
        }

        try
        {
            await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConcurrencyConflictException)
        {
            return TResponse.Failure(Error.Conflict("concurrency.conflict", "Rekord został zmieniony przez inny proces."));
        }

        return response;
    }
}
