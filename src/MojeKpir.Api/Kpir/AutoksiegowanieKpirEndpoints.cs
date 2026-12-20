using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kpir.Autoksiegowanie;

namespace MojeKpir.Api.Kpir;

/// <summary>Rejestr auto-księgowania dokumentów do KPiR (ADR-074): wpisy utworzone, pominięte (metoda kasowa) i odrzucone do ponowienia.</summary>
public sealed class ListaAutoksiegowaniaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/autoksiegowanie", async (string? status, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaAutoksiegowania(status, limit), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

/// <summary>Ręczne ponowienie odrzuconego auto-księgowania (np. po odblokowaniu okresu).</summary>
public sealed class PonowAutoksiegowanieEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/autoksiegowanie/{id:guid}/ponow", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PonowAutoksiegowanie(id), ct)).ToHttpResult())
            .RequirePermission("kpir.edycja");
}
