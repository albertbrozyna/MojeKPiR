using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Ocr;

namespace MojeKpir.Api.Ocr;

public sealed record ZlecOcrRequest(Guid ZalacznikId, int? Wersja);

public sealed record AkceptujOcrRequest(Dictionary<string, string?> Pola, KontrahentOcrWybor? Kontrahent);

/// <summary>Zlecenie odczytu danych z załącznika (asynchroniczne): 202 + <c>Location</c> zadania; wynik to szkic do przeglądu.</summary>
public sealed class RequestOcrEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ocr/zadania", async (ZlecOcrRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new ZlecOcr(body.ZalacznikId, body.Wersja), ct);
                return wynik.IsSuccess ? Results.Accepted($"/api/v1/ocr/zadania/{wynik.Value.Id}", wynik.Value) : wynik.ToHttpResult();
            })
            .Produces<ZadanieOcrDto>(StatusCodes.Status202Accepted)
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("ocr.zlec");
}

public sealed class ListOcrJobsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ocr/zadania", async (Guid? zalacznikId, string? status, int? limit, string? kursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaZadanOcr(zalacznikId, status, limit, kursor), ct)).ToHttpResult())
            .RequirePermission("ocr.odczyt");
}

public sealed class GetOcrJobEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ocr/zadania/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzZadanieOcr(id), ct)).ToHttpResult())
            .RequirePermission("ocr.odczyt");
}

public sealed class AcceptOcrJobEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ocr/zadania/{id:guid}/akceptuj", async (Guid id, AkceptujOcrRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AkceptujZadanieOcr(id, body.Pola ?? [], body.Kontrahent), ct)).ToHttpResult())
            .RequirePermission("ocr.akceptuj");
}

public sealed class RejectOcrJobEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ocr/zadania/{id:guid}/odrzuc", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OdrzucZadanieOcr(id), ct)).ToHttpResult())
            .RequirePermission("ocr.akceptuj");
}

public sealed class OcrCapabilitiesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ocr/mozliwosci", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MozliwosciOcr(), ct)).ToHttpResult())
            .RequirePermission("ocr.odczyt");
}
