using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.SrodkiTrwale.Jpk;

namespace MojeKpir.Api.SrodkiTrwale;

/// <summary>Generuje JPK_ST roczny (cel 1/2) lub na żądanie (cel 0); operacje na zapisanym pliku — wspólne trasy <c>kpir/jpk/{id}</c>.</summary>
public sealed class GenerujJpkStEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("jpk/st", async (GenerujJpkStDto body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new GenerujJpkSt(body) { IdempotencyKey = key }, ct)).ToCreatedResult(w => $"/api/v1/kpir/jpk/{w.Plik.Id}"))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("jpk.generuj");
}

public sealed class MetadaneGenerowaniaJpkStEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("jpk/st/metadane-generowania", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneGenerowaniaJpkSt(), ct)).ToHttpResult())
            .RequirePermission("jpk.odczyt");
}

/// <summary>Sposób nabycia, przyczyna wykreślenia i numer KSeF zbycia — także po pierwszym odpisie.</summary>
public sealed class UzupelnijDaneEwidencjiSrodkaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("srodki-trwale/{id:guid}/dane-ewidencji", async (Guid id, DaneEwidencjiSrodkaDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UzupelnijDaneEwidencjiSrodka(id, body), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.edycja");
}
