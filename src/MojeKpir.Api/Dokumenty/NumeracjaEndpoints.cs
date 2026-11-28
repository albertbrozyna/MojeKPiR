using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;

namespace MojeKpir.Api.Dokumenty;

public sealed class ListSerieEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("serie-numeracji", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaSeriiNumeracji(), ct)).ToHttpResult())
            .RequirePermission("numeracja.odczyt");
}

public sealed class CreateSeriaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("serie-numeracji", async (SeriaNumeracjiDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzSerieNumeracji(body) { IdempotencyKey = key }, ct)).ToCreatedResult(s => $"/api/v1/serie-numeracji/{s.Id}"))
            .RequirePermission("numeracja.zarzadzaj");
}

public sealed class UpdateSeriaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("serie-numeracji/{id:guid}", async (Guid id, SeriaNumeracjiDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienSerieNumeracji(id, body), ct)).ToHttpResult())
            .RequirePermission("numeracja.zarzadzaj");
}

public sealed class DeactivateSeriaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("serie-numeracji/{id:guid}/dezaktywuj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DezaktywujSerie(id), ct)).ToHttpResult())
            .RequirePermission("numeracja.zarzadzaj");
}

public sealed class NextNumberEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("serie-numeracji/{id:guid}/nastepny-numer", async (Guid id, DateOnly? data, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PodgladNastepnegoNumeru(id, data), ct)).ToHttpResult())
            .RequirePermission("numeracja.odczyt");
}
