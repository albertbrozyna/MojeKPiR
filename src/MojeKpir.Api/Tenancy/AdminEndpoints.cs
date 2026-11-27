using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Admin;

namespace MojeKpir.Api.Tenancy;

/// <summary>Metadane endpointu: wymaga flagi administratora instancji (sprawdzanej w handlerze), bez kontekstu tenanta.</summary>
public sealed record RequireInstanceAdminMetadata;

public sealed class ListOutboxDeadLetterEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("admin/outbox/dead-letter", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaDeadLetterOutbox(), ct)).ToHttpResult())
            .RequireAuthorization()
            .WithMetadata(new RequireInstanceAdminMetadata());
}

public sealed class RequeueOutboxMessageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("admin/outbox/{id:guid}/ponow", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PonowWiadomosc(id), ct)).ToHttpResult())
            .RequireAuthorization()
            .WithMetadata(new RequireInstanceAdminMetadata());
}
