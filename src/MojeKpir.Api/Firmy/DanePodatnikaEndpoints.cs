using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Firmy;

namespace MojeKpir.Api.Firmy;

public sealed class GetDanePodatnikaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/podatnik", async (IDispatcher dispatcher, CancellationToken ct) =>
            (await dispatcher.Send(new PobierzDanePodatnika(), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

public sealed class PutDanePodatnikaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("firma/podatnik", async (UstawDanePodatnikaDane body, IDispatcher dispatcher, CancellationToken ct) =>
            (await dispatcher.Send(new UstawDanePodatnika(body), ct)).ToHttpResult())
            .RequirePermission("firma.edycja");
}
