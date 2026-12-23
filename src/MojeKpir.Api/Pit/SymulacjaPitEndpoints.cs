using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Pit;
using MojeKpir.Domain.Pit;

namespace MojeKpir.Api.Pit;

/// <summary>Zapytanie bez skutków ubocznych; POST ze względu na liczbę założeń.</summary>
public sealed class SimulatePitEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pit/symulacja", async (ZalozeniaSymulacjiPit body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SymulujFormyOpodatkowania(body), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class GetPitSimulationFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/symulacja/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneSymulacjiPit(), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class ListPitScenariosEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/symulacja/scenariusze", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaScenariuszyPit(), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class SavePitScenarioEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pit/symulacja/scenariusze", async (
                ScenariuszPitDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZapiszScenariuszPit(body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("pit.symulacja");
}

public sealed class DeletePitScenarioEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("pit/symulacja/scenariusze/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunScenariuszPit(id), ct)).ToHttpResult())
            .RequirePermission("pit.symulacja");
}
