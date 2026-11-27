using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
//#if (Idempotent)
using MojeKpir.Application.Tenancy.Idempotency;
//#endif
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.SliceModule;

//#if (IsCommand)
/// <summary>Komenda wygenerowana szablonem mojekpir-slice: uprawnienie jest obowiązkowe, audyt i transakcja są automatyczne.</summary>
[RequiresPermission("slice.permission")]
//#if (Idempotent)
public sealed record SliceAction(Guid Id) : ICommand, ITenantScoped, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}
//#else
public sealed record SliceAction(Guid Id) : ICommand, ITenantScoped;
//#endif

public sealed class SliceActionValidator : AbstractValidator<SliceAction>
{
    public SliceActionValidator() => RuleFor(x => x.Id).NotEmpty();
}

internal sealed class SliceActionHandler : IRequestHandler<SliceAction, Result>
{
    public Task<Result> Handle(SliceAction request, CancellationToken cancellationToken) =>
        Task.FromResult<Result>(Error.Failure("niezaimplementowano", "Handler SliceAction wymaga implementacji."));
}
//#else
/// <summary>Zapytanie wygenerowane szablonem mojekpir-slice: uprawnienie jest obowiązkowe.</summary>
public sealed record SliceActionDto(Guid Id);

[RequiresPermission("slice.permission")]
public sealed record SliceAction(Guid Id) : IQuery<SliceActionDto>, ITenantScoped;

public sealed class SliceActionValidator : AbstractValidator<SliceAction>
{
    public SliceActionValidator() => RuleFor(x => x.Id).NotEmpty();
}

internal sealed class SliceActionHandler : IRequestHandler<SliceAction, Result<SliceActionDto>>
{
    public Task<Result<SliceActionDto>> Handle(SliceAction request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<SliceActionDto>>(Error.Failure("niezaimplementowano", "Handler SliceAction wymaga implementacji."));
}
//#endif
