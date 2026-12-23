using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;

namespace MojeKpir.Api.Dokumenty;

public sealed class ListOrderInvoicesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}/zamowienie", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DokumentyZamowienia(id), ct)).ToHttpResult())
            .RequirePermission("faktury.odczyt");
}

public sealed class CreateNextAdvanceInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury/{id:guid}/zaliczki", async (Guid id, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzNastepnaZaliczke(id) { IdempotencyKey = key }, ct)).ToCreatedResult(f => $"/api/v1/faktury/{f.Id}"))
            .RequirePermission("faktury.edycja");
}

public sealed class CreateFinalInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury/{id:guid}/rozliczenie", async (Guid id, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzFaktureKoncowa(id) { IdempotencyKey = key }, ct)).ToCreatedResult(f => $"/api/v1/faktury/{f.Id}"))
            .RequirePermission("faktury.edycja");
}

public sealed class CreateInvoiceFromProformaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury/{id:guid}/faktura", async (Guid id, string? typ, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzFaktureZProformy(id, typ) { IdempotencyKey = key }, ct)).ToCreatedResult(f => $"/api/v1/faktury/{f.Id}"))
            .RequirePermission("faktury.edycja");
}
