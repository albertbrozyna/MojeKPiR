using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Firmy;

namespace MojeKpir.Api.Firmy;

public sealed class ListaRodzajowUlgEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/ulgi/rodzaje", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaRodzajowUlg(), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}
