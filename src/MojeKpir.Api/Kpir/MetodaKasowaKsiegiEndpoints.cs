using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kpir.Autoksiegowanie;

namespace MojeKpir.Api.Kpir;

public sealed record MetodaKasowaDokumentuRequest(bool Stosuj);

public sealed class UstawMetodeKasowaDokumentuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kpir/autoksiegowanie/{id:guid}/metoda-kasowa", async (Guid id, MetodaKasowaDokumentuRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawMetodeKasowaDokumentu(id, body.Stosuj), ct)).ToHttpResult())
            .RequirePermission("kpir.edycja");
}

public sealed class PrzeliczMetodeKasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/metoda-kasowa/{rok:int}/przelicz", async (int rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzeliczMetodeKasowa(rok), ct)).ToHttpResult())
            .RequirePermission("kpir.edycja");
}
