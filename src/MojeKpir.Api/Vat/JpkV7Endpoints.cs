using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Vat.Jpk;

namespace MojeKpir.Api.Vat;

/// <summary>Generuje JPK_V7M albo JPK_V7K (wg okresu rozliczania VAT firmy); operacje na zapisanym pliku — wspólne trasy <c>kpir/jpk/{id}</c>.</summary>
public sealed class GenerateJpkV7Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("jpk/v7", async (GenerujJpkV7Dto body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new GenerujJpkV7(body) { IdempotencyKey = key }, ct)).ToCreatedResult(w => $"/api/v1/kpir/jpk/{w.Plik.Id}"))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("jpk.generuj");
}

public sealed class GetJpkV7FormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("jpk/v7/metadane-generowania", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneGenerowaniaJpkV7(), ct)).ToHttpResult())
            .RequirePermission("jpk.odczyt");
}

public sealed class SetVatEntryJpkMarksEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("vat/zapisy/{id:guid}/oznaczenia", async (Guid id, OznaczeniaJpkVatDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OznaczZapisVat(id, body), ct)).ToHttpResult())
            .RequirePermission("vat.edycja");
}

public sealed class GetVatEntryJpkMarksMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/zapisy/{id:guid}/oznaczenia/metadane", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneOznaczenJpk(id), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}
