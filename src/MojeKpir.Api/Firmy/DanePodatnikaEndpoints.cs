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
            .RequirePermission("firma-podatnik.wglad");
}

public sealed class PutDanePodatnikaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("firma/podatnik", async (ZapiszDanePodatnikaDane body, IDispatcher dispatcher, CancellationToken ct) =>
            (await dispatcher.Send(new ZapiszDanePodatnika(body), ct)).ToHttpResult())
            .RequirePermission("firma-podatnik.edycja");
}

public sealed class GetDanePodatnikaFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/podatnik/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
            (await dispatcher.Send(new MetadaneFormularzaPodatnikaZapytanie(), ct)).ToHttpResult())
            .RequirePermission("firma-podatnik.wglad");
}
