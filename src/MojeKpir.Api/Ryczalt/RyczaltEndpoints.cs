using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Ryczalt;

namespace MojeKpir.Api.Ryczalt;

public sealed class ListaRyczaltuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ryczalt/okresy", async (int? rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RyczaltRoku(rok), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}

public sealed class MetadaneListyRyczaltuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ryczalt/okresy/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyRyczaltu(), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}

public sealed class MetadaneRyczaltuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ryczalt/okresy/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneRyczaltu(), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}

public sealed class PobierzRyczaltEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ryczalt/okresy/{okres}", async (string okres, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzRyczalt(okres), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}

public sealed class ZatwierdzRyczaltEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ryczalt/okresy/{okres}/zatwierdz", async (string okres, ZatwierdzenieRyczaltuDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZatwierdzRyczalt(okres, body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("ryczalt.zatwierdz");
}

public sealed class RozliczenieRoczneRyczaltuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ryczalt/rozliczenie-roczne", async (int? rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RozliczenieRoczneRyczaltu(rok), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}
