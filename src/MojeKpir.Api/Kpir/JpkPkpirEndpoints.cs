using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Kpir.Jpk;

namespace MojeKpir.Api.Kpir;

public sealed record OznaczenieWyslaniaJpkBody(string? NumerReferencyjny, DateOnly DataWyslania);

/// <summary>Generuje JPK_PKPIR (3): roczny (cel 1/2) lub na żądanie (cel 0) — walidacja XSD, archiwizacja ze skrótem SHA-256; plik niezgodny ze schematem nie jest zapisywany.</summary>
public sealed class GenerujJpkPkpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/jpk/pkpir", async (GenerujJpkPkpirDto body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new GenerujJpkPkpir(body) { IdempotencyKey = key }, ct)).ToCreatedResult(w => $"/api/v1/kpir/jpk/{w.Plik.Id}"))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("jpk.generuj");
}

public sealed class ListaPlikowJpkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/jpk", async (string? rodzaj, int? rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaPlikowJpk(rodzaj, rok), ct)).ToHttpResult())
            .RequirePermission("jpk.odczyt");
}

public sealed class PobierzPlikJpkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/jpk/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzPlikJpk(id), ct)).ToHttpResult())
            .RequirePermission("jpk.odczyt");
}

/// <summary>Pobranie pliku XML (audytowane); treść nie jest interpretowana przez przeglądarkę.</summary>
public sealed class PobierzTrescPlikuJpkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/jpk/{id:guid}/plik", async (Guid id, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzTrescPlikuJpk(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var t = wynik.Value;
                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
                http.Response.Headers["X-Content-SHA256"] = t.Sha256;
                http.Response.Headers[HeaderNames.ContentLength] = t.Tresc.Length.ToString(CultureInfo.InvariantCulture);
                return Results.File(t.Tresc, t.TypTresci, t.Nazwa, enableRangeProcessing: false);
            })
            .RequirePermission("jpk.odczyt");
}

/// <summary>Ponowna walidacja zapisanego pliku XSD i kontrola skrótu archiwum.</summary>
public sealed class WalidujPlikJpkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/jpk/{id:guid}/walidacja", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WalidujPlikJpk(id), ct)).ToHttpResult())
            .RequirePermission("jpk.odczyt");
}

public sealed class ZatwierdzPlikJpkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/jpk/{id:guid}/zatwierdz", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZatwierdzPlikJpk(id), ct)).ToHttpResult())
            .RequirePermission("jpk.zatwierdz");
}

/// <summary>Ręczne oznaczenie wysłania (tryb awaryjny, 07d wprowadzi wysyłkę przez bramkę MF); blokuje miesiące księgi objęte plikiem.</summary>
public sealed class OznaczPlikJpkJakoWyslanyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/jpk/{id:guid}/oznacz-wyslany", async (Guid id, OznaczenieWyslaniaJpkBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OznaczPlikJpkJakoWyslany(id, body.NumerReferencyjny, body.DataWyslania), ct)).ToHttpResult())
            .RequirePermission("jpk.zatwierdz");
}
