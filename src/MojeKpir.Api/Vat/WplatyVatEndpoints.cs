using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Vat;

namespace MojeKpir.Api.Vat;

public sealed class ListVatPaymentsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/wplaty", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaWplatVat(rok), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetVatPaymentsListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/wplaty/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyWplatVat(), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetVatPaymentFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/wplaty/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneWplatyVat(), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class RegisterVatPaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("vat/wplaty", async (WplataVatDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZarejestrujWplateVat(body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("vat.edycja");
}

public sealed class DeleteVatPaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("vat/wplaty/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunWplateVat(id), ct)).ToHttpResult())
            .RequirePermission("vat.edycja");
}
