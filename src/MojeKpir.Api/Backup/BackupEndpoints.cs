using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Api.Zalaczniki;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Backup;

namespace MojeKpir.Api.Backup;

public sealed record UtworzKopieRequest(string? Haslo);

/// <summary>Opis formularza przywracania wyłącznie dla dokumentacji OpenAPI (pole <c>haslo</c> musi poprzedzać plik).</summary>
public sealed record PrzywrocKopieFormularz(string Haslo, IFormFile Plik);

public sealed class UtworzKopieZapasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kopie-zapasowe", async (UtworzKopieRequest body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new UtworzKopieZapasowa(body.Haslo) { IdempotencyKey = key }, ct);
                return wynik.IsSuccess ? Results.Accepted($"/api/v1/kopie-zapasowe/{wynik.Value.Id}", wynik.Value) : wynik.ToHttpResult();
            })
            .Produces<KopiaZapasowaOdpowiedz>(StatusCodes.Status202Accepted)
            .RequirePermission("backup.utworz");
}

public sealed class ListaKopiiZapasowychEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kopie-zapasowe", async (int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaKopiiZapasowych(limit), ct)).ToHttpResult())
            .RequirePermission("backup.odczyt");
}

public sealed class PobierzKopieZapasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kopie-zapasowe/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzKopieZapasowa(id), ct)).ToHttpResult())
            .RequirePermission("backup.odczyt");
}

public sealed class PobierzPlikKopiiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kopie-zapasowe/{id:guid}/plik", async (Guid id, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzPlikKopii(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var plik = wynik.Value;
                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
                http.Response.Headers["X-Content-SHA256"] = plik.Sha256;
                http.Response.Headers[HeaderNames.ContentLength] = plik.Rozmiar.ToString(CultureInfo.InvariantCulture);
                return Results.File(plik.Tresc, "application/octet-stream", plik.Nazwa, enableRangeProcessing: false);
            })
            .RequirePermission("backup.utworz");
}

public sealed class PrzywrocKopieZapasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var limit = app.ServiceProvider.GetRequiredService<IOptions<BackupOptions>>().Value.MaksRozmiarBajtow + (1024 * 1024);
        app.MapPost("kopie-zapasowe/przywroc", (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                MultipartUpload.WithFileAsync(request, async (pola, _, plik) =>
                {
                    pola.TryGetValue("haslo", out var haslo);
                    var wynik = await dispatcher.Send(new PrzywrocKopieZapasowa(haslo, plik), ct);
                    return wynik.IsSuccess ? Results.Accepted($"/api/v1/kopie-zapasowe/przywrocenia/{wynik.Value.Id}", wynik.Value) : wynik.ToHttpResult();
                }, ct))
            .Accepts<PrzywrocKopieFormularz>("multipart/form-data")
            .Produces<PrzywrocenieOdpowiedz>(StatusCodes.Status202Accepted)
            .WithMetadata(new RequestSizeLimitAttribute(limit))
            .RequirePermission("backup.przywroc");
    }
}

public sealed class PobierzPrzywrocenieEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kopie-zapasowe/przywrocenia/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzPrzywrocenie(id), ct)).ToHttpResult())
            .RequirePermission("backup.przywroc");
}
