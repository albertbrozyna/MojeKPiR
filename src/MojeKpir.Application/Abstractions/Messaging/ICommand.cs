using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Abstractions.Messaging;

/// <summary>Marker wszystkich komend (z wartością i bez) — używany do ograniczeń behaviors.</summary>
public interface IBaseCommand;

public interface ICommand : IRequest<Result>, IBaseCommand;

public interface ICommand<TResponse> : IRequest<Result<TResponse>>, IBaseCommand;
