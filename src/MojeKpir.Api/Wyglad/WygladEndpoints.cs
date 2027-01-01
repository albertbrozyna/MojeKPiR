using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Wyglad;

namespace MojeKpir.Api.Wyglad;

public sealed record PaletaFirmyRequest(string? Paleta);

public sealed class GetWygladEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyglad", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzWyglad(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class SetWygladEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("wyglad", async (UstawWyglad body, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(body, ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class SetWygladFirmyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("wyglad/firma", async (PaletaFirmyRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawWygladFirmy(body.Paleta), ct)).ToHttpResult())
            .RequirePermission("uklady.firma");
}
