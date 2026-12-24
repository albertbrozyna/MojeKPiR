using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Przelewy;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Przelewy;

public sealed class ListTransferBatchesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("paczki-przelewow", async (
                string? stan, DateOnly? dataOd, DateOnly? dataDo, string? q, string? sort, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajPaczekPrzelewow(stan, dataOd, dataDo, q, sort, limit, cursor), ct)).ToHttpResult())
            .RequirePermission("przelewy.odczyt");
}

public sealed class GetTransferBatchEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("paczki-przelewow/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzPaczkePrzelewow(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var context = new ActionContext((await permissions.GetAsync(ct))?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<PaczkaPrzelewowDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .Produces<ResourceResponse<PaczkaPrzelewowDto>>().RequirePermission("przelewy.odczyt");
}

public sealed class CreateTransferBatchEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("paczki-przelewow", async (PaczkaDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzPaczkePrzelewow(body) { IdempotencyKey = key }, ct)).ToCreatedResult(p => $"/api/v1/paczki-przelewow/{p.Id}"))
            .RequirePermission("przelewy.przygotuj");
}

public sealed class UpdateTransferBatchEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("paczki-przelewow/{id:guid}", async (Guid id, PaczkaDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienPaczkePrzelewow(id, body), ct)).ToHttpResult())
            .RequirePermission("przelewy.przygotuj");
}

public sealed class VerifyTransferBatchEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("paczki-przelewow/{id:guid}/weryfikuj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZweryfikujPaczkePrzelewow(id), ct)).ToHttpResult())
            .RequirePermission("przelewy.przygotuj");
}

public sealed record AkceptacjaRyzykaDane(string? Uzasadnienie);

public sealed class AcceptTransferRiskEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("paczki-przelewow/{id:guid}/pozycje/{pozycjaId:guid}/akceptuj-ryzyko", async (
                Guid id, Guid pozycjaId, AkceptacjaRyzykaDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AkceptujRyzykoPrzelewu(id, pozycjaId, body.Uzasadnienie), ct)).ToHttpResult())
            .RequirePermission("przelewy.akceptuj-ryzyko");
}

public sealed class GenerateTransferFileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("paczki-przelewow/{id:guid}/generuj", async (Guid id, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new GenerujPlikPaczki(id) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("przelewy.generuj");
}

public sealed class DownloadTransferFileEndpoint : IEndpoint
{
    public const string NaglowekSkrotu = "X-Content-SHA256";

    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("paczki-przelewow/{id:guid}/plik", async (Guid id, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzPlikPaczki(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
                http.Response.Headers[NaglowekSkrotu] = wynik.Value.Skrot;

                // Bajty bez zmian i bez podawania kodowania: przeglądarka nie może go „poprawić”.
                return Results.File(wynik.Value.Tresc, "application/octet-stream", wynik.Value.NazwaPliku, enableRangeProcessing: false);
            })
            .RequirePermission("przelewy.generuj");
}

public sealed record RealizacjaPaczkiDane(DateOnly? DataZaplaty = null);

public sealed class SettleTransferBatchEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("paczki-przelewow/{id:guid}/zrealizowana", async (Guid id, RealizacjaPaczkiDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OznaczPaczkeZrealizowana(id, body.DataZaplaty), ct)).ToHttpResult())
            .RequirePermission("przelewy.przygotuj");
}

public sealed record AnulowaniePaczkiDane(string? Powod);

public sealed class CancelTransferBatchEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("paczki-przelewow/{id:guid}/anuluj", async (Guid id, AnulowaniePaczkiDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnulujPaczkePrzelewow(id, body.Powod), ct)).ToHttpResult())
            .RequirePermission("przelewy.przygotuj");
}
