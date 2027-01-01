using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Vat.Jpk;

namespace MojeKpir.Api.Vat;

public sealed class GetVatMonthJpkMarksEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/oznaczenia/{miesiac}", async (string miesiac, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new OznaczeniaMiesiaca(miesiac), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class SetVatEntriesJpkMarkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("vat/oznaczenia", async (OznaczZapisyVat body, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(body, ct)).ToHttpResult())
            .RequirePermission("vat.edycja");
}
