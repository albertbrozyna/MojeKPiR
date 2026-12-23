using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;

namespace MojeKpir.Api.Dokumenty;

public sealed class CreateInvoiceCorrectionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury/{id:guid}/korekty", async (Guid id, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzKorekteFaktury(id) { IdempotencyKey = key }, ct)).ToCreatedResult(f => $"/api/v1/faktury/{f.Id}"))
            .RequirePermission("faktury.korekty");
}

public sealed class ListInvoiceCorrectionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}/korekty", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KorektyFaktury(id), ct)).ToHttpResult())
            .RequirePermission("faktury.odczyt");
}
