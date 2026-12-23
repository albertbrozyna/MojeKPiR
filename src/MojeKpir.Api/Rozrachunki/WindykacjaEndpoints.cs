using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Dokumenty;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty.Wydruki;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Rozrachunki;

public sealed record PowodAnulowaniaPisma(string? Powod);

public sealed class GetCollectionLetterEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("windykacja/pisma/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzPismo(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var context = new ActionContext((await permissions.GetAsync(ct))?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<PismoDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class DownloadCollectionLetterPdfEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("windykacja/pisma/{id:guid}/pdf", async (Guid id, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                PdfOdpowiedz.Plik(await dispatcher.Send(new PobierzPdfPisma(id), ct), http))
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class SearchCollectionLettersEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("windykacja/pisma", async (string? rodzaj, Guid? kontrahentId, bool? anulowane, string? q, string? sort, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajPism(q, rodzaj, kontrahentId, anulowane, sort, limit, cursor), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class GetCollectionLettersListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("windykacja/pisma/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyPism(), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class GetCollectionLetterFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("windykacja/pisma/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadanePisma(), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class PreviewCollectionLetterEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("windykacja/pisma/podglad", async (PismoDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PodgladPisma(body), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class IssueCollectionLetterEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("windykacja/pisma", async (PismoDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WystawPismo(body) { IdempotencyKey = key }, ct)).ToCreatedResult(p => $"/api/v1/windykacja/pisma/{p.Id}"))
            .RequirePermission("windykacja.edycja");
}

public sealed class CancelCollectionLetterEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("windykacja/pisma/{id:guid}/anuluj", async (Guid id, PowodAnulowaniaPisma body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnulujPismo(id, body.Powod), ct)).ToHttpResult())
            .RequirePermission("windykacja.edycja");
}

public sealed class GetCollectionLetterEmailProposalEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("windykacja/pisma/{id:guid}/wysylki/propozycja", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PropozycjaWysylkiPisma(id), ct)).ToHttpResult())
            .RequirePermission("windykacja.edycja");
}

public sealed class ListCollectionLetterEmailsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("windykacja/pisma/{id:guid}/wysylki", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WysylkiPisma(id), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class SendCollectionLetterEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("windykacja/pisma/{id:guid}/wyslij-email", async (Guid id, WysylkaFakturyDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WyslijPismo(id, body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("windykacja.edycja");
}
