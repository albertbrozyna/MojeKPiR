using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Tenancy.Abstractions;

namespace MojeKpir.Api.Kontrahenci;

public sealed record RachunekKontrahentaRequest(string Numer, string? Waluta);

public sealed class SearchKontrahenciEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kontrahenci", async (
                string? q, string? oznaczenie, string? kraj, bool? zarchiwizowani, string? sort, int? limit, string? cursor,
                HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajKontrahentow(q, oznaczenie, kraj, zarchiwizowani ?? false, sort, limit, cursor, PolaWlasne.CustomFieldQueryParser.Parse(http.Request.Query)), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.odczyt");
}

public sealed class CreateKontrahentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kontrahenci", async (KontrahentDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzKontrahenta(body) { IdempotencyKey = key }, ct)).ToCreatedResult(k => $"/api/v1/kontrahenci/{k.Id}"))
            .RequirePermission("kontrahenci.edycja");
}

public sealed class GetKontrahentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kontrahenci/{id:guid}", async (
                Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzKontrahenta(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<KontrahentSzczegolyDto>(wynik.Value, await actions.ForAsync(wynik.Value.Kontrahent, context, ct)));
            })
            .RequirePermission("kontrahenci.odczyt");
}

public sealed class UpdateKontrahentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kontrahenci/{id:guid}", async (Guid id, KontrahentDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienKontrahenta(id, body), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.edycja");
}

public sealed class ArchiveKontrahentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kontrahenci/{id:guid}/archiwizuj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZarchiwizujKontrahenta(id), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.edycja");
}

public sealed class RestoreKontrahentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kontrahenci/{id:guid}/przywroc", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzywrocKontrahenta(id), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.edycja");
}

public sealed class KontrahentHistoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kontrahenci/{id:guid}/historia", async (Guid id, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new HistoriaKontrahenta(id, limit), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.odczyt");
}

public sealed class AddRachunekKontrahentaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kontrahenci/{id:guid}/rachunki", async (Guid id, RachunekKontrahentaRequest body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new DodajRachunekKontrahenta(id, body.Numer, body.Waluta), ct))
                    .ToCreatedResult(r => $"/api/v1/kontrahenci/{id}/rachunki/{r.Id}");
            })
            .RequirePermission("kontrahenci.edycja");
}

public sealed class DeleteRachunekKontrahentaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("kontrahenci/{id:guid}/rachunki/{rachunekId:guid}", async (Guid id, Guid rachunekId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunRachunekKontrahenta(id, rachunekId), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.edycja");
}

public sealed class KontrahentFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kontrahenci/metadane-formularza", async (Guid? id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaKontrahenta(id), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.odczyt");
}

public sealed class KontrahentListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kontrahenci/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyKontrahentow(), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.odczyt");
}
