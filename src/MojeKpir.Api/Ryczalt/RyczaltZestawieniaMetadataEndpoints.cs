using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Ryczalt;

namespace MojeKpir.Api.Ryczalt;

public sealed class MetadaneMiesiecyEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ewidencja-przychodow/okresy/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneMiesiecyEwidencji(), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}

public sealed class MetadaneRozliczeniaRocznegoRyczaltuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ryczalt/rozliczenie-roczne/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneRozliczeniaRocznegoRyczaltu(), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}
