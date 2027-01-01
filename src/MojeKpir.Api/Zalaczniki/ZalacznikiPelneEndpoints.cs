using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Zalaczniki;

namespace MojeKpir.Api.Zalaczniki;

public sealed class HistoriaWersjiZalacznikaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zalaczniki/{id:guid}/wersje", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new HistoriaWersjiZalacznika(id), ct)).ToHttpResult())
            .Produces<IReadOnlyList<WersjaZalacznikaDto>>()
            .RequirePermission("zalaczniki.odczyt");
}

public sealed class DownloadWersjaZalacznikaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zalaczniki/{id:guid}/wersje/{nr:int}/tresc", async (Guid id, int nr, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                ZalacznikiHttp.Tresc(http, await dispatcher.Send(new PobierzTrescZalacznika(id, nr), ct)))
            .RequirePermission("zalaczniki.odczyt");
}

public sealed class SetTagiZalacznikaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("zalaczniki/{id:guid}/tagi", async (Guid id, TagiZalacznikaRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OtagujZalacznik(id, body.Tagi, body.Opis), ct)).ToHttpResult())
            .RequirePermission("zalaczniki.dodaj");
}

public sealed class KandydaciDoUsunieciaZalacznikowEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zalaczniki/retencja/kandydaci", async (int? limit, string? kursor, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KandydaciDoUsunieciaZalacznikow(limit, kursor ?? cursor), ct)).ToHttpResult())
            .Produces<CursorPage<KandydatDoUsunieciaDto>>()
            .RequirePermission("zalaczniki.usun");
}

public sealed class PrzeskanujZalacznikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zalaczniki/{id:guid}/skanuj", async (Guid id, [FromQuery] int? wersja, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzeskanujZalacznik(id, wersja), ct)).ToHttpResult())
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("zalaczniki.dodaj");
}
