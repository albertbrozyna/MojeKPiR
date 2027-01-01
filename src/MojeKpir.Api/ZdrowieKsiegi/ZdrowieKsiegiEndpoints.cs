using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.ZdrowieKsiegi;

namespace MojeKpir.Api.ZdrowieKsiegi;

/// <summary>Kontrole spójności ksiąg za okres (ADR-109).</summary>
public sealed class ZdrowieKsiegiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zdrowie-ksiegi", async (string? okres, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzZdrowieKsiegi(okres), ct)).ToHttpResult())
            .Produces<ZdrowieKsiegiDto>()
            .RequirePermission("zdrowie-ksiegi.odczyt");
}
