using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Extensibility.SampleModule;

public sealed record PingSampleQuery(string Text) : IQuery<SampleResource>;

public sealed class PingSampleQueryValidator : AbstractValidator<PingSampleQuery>
{
    public PingSampleQueryValidator() => RuleFor(x => x.Text).NotEmpty();
}

internal sealed class PingSampleQueryHandler : IRequestHandler<PingSampleQuery, Result<SampleResource>>
{
    public Task<Result<SampleResource>> Handle(PingSampleQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(Result<SampleResource>.Success(new SampleResource(request.Text)));
}
