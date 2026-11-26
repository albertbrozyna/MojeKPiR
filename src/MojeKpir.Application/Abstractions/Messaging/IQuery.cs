using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Abstractions.Messaging;

public interface IQuery<TResponse> : IRequest<Result<TResponse>>;
