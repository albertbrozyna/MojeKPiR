using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Ryczalt.Jpk;

namespace MojeKpir.Api.Ryczalt;

/// <summary>Generuje JPK_EWP roczny (cel 1/2) lub na żądanie (cel 0); operacje na zapisanym pliku — wspólne trasy <c>kpir/jpk/{id}</c>.</summary>
public sealed class GenerujJpkEwpEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("jpk/ewp", async (GenerujJpkEwpDto body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new GenerujJpkEwp(body) { IdempotencyKey = key }, ct)).ToCreatedResult(w => $"/api/v1/kpir/jpk/{w.Plik.Id}"))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("jpk.generuj");
}

public sealed class MetadaneGenerowaniaJpkEwpEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("jpk/ewp/metadane-generowania", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneGenerowaniaJpkEwp(), ct)).ToHttpResult())
            .RequirePermission("jpk.odczyt");
}
