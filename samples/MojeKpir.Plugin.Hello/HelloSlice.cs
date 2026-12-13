using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Plugin.Hello;

public sealed record PowitanieDto(string Tekst);

// Żądania pluginu przechodzą przez te same behaviory co rdzeń: tenant, uprawnienie, walidacja.
[RequiresPermission("hello.odczyt")]
public sealed record PobierzPowitanie(string? Imie) : IQuery<PowitanieDto>, ITenantScoped;

[RequiresPermission("hello.edytuj")]
public sealed record UstawPowitanie(string Tekst) : ICommand<PowitanieDto>, ITenantScoped;

public sealed class UstawPowitanieValidator : AbstractValidator<UstawPowitanie>
{
    public UstawPowitanieValidator() => RuleFor(x => x.Tekst).NotEmpty().MaximumLength(100);
}

// Teksty pluginu idą przez ITranslator; własny katalog (Tlumaczenia/hello.*.json) trafia do wspólnego katalogu rdzenia.
internal sealed class PobierzPowitanieHandler(ITranslator translator) : IRequestHandler<PobierzPowitanie, Result<PowitanieDto>>
{
    public Task<Result<PowitanieDto>> Handle(PobierzPowitanie request, CancellationToken cancellationToken) =>
        Task.FromResult(Result<PowitanieDto>.Success(new PowitanieDto(
            translator.T("hello.powitanie", new Dictionary<string, object?> { ["imie"] = request.Imie ?? translator.T("hello.swiat") }))));
}

internal sealed class UstawPowitanieHandler : IRequestHandler<UstawPowitanie, Result<PowitanieDto>>
{
    public Task<Result<PowitanieDto>> Handle(UstawPowitanie request, CancellationToken cancellationToken) =>
        Task.FromResult(Result<PowitanieDto>.Success(new PowitanieDto(request.Tekst)));
}

public sealed class GetPowitanieEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("hello/powitanie", async (string? imie, IDispatcher dispatcher, CancellationToken ct) =>
            (await dispatcher.Send(new PobierzPowitanie(imie), ct)).ToHttpResult())
            .RequirePermission("hello.odczyt");
}

public sealed record UstawPowitanieRequest(string Tekst);

public sealed class PutPowitanieEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("hello/powitanie", async (UstawPowitanieRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            (await dispatcher.Send(new UstawPowitanie(body.Tekst), ct)).ToHttpResult())
            .RequirePermission("hello.edytuj");
}
