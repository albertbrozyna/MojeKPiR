using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Dokumenty;

public sealed class DocumentTypesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("typy-dokumentow", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaTypowDokumentow(), ct)).ToHttpResult())
            .RequirePermission("faktury.odczyt");
}

public sealed class SearchInvoicesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury", async (
                string? q, string? status, string? typ, DateOnly? dataOd, DateOnly? dataDo, Guid? kontrahentId, string? sort, int? limit, string? cursor,
                HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new SzukajFaktur(q, status, typ, dataOd, dataDo, kontrahentId, sort, limit, cursor, PolaWlasne.CustomFieldQueryParser.Parse(http.Request.Query)), ct)).ToHttpResult())
            .RequirePermission("faktury.odczyt");
}

public sealed class CreateInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury", async (FakturaDane body, string? typ, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzFakture(body, typ) { IdempotencyKey = key }, ct)).ToCreatedResult(f => $"/api/v1/faktury/{f.Id}"))
            .RequirePermission("faktury.edycja");
}

public sealed class PreviewInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury/przelicz", async (FakturaDane body, Guid? id, string? typ, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzeliczFakture(body, id, typ), ct)).ToHttpResult())
            .RequirePermission("faktury.odczyt");
}

public sealed class GetInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzFakture(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<FakturaDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("faktury.odczyt");
}

public sealed class UpdateInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("faktury/{id:guid}", async (Guid id, FakturaDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienFakture(id, body), ct)).ToHttpResult())
            .RequirePermission("faktury.edycja");
}

public sealed class DeleteInvoiceDraftEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("faktury/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunSzkicFaktury(id), ct)).ToHttpResult())
            .RequirePermission("faktury.edycja");
}

public sealed class IssueInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury/{id:guid}/wystaw", async (Guid id, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WystawFakture(id) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("faktury.wystaw");
}

public sealed class InvoiceHistoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}/historia", async (Guid id, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new HistoriaFaktury(id, limit), ct)).ToHttpResult())
            .RequirePermission("faktury.odczyt");
}

public sealed class InvoiceFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/metadane-formularza", async (Guid? id, DateOnly? naDzien, string? typ, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaFaktury(id, naDzien, typ), ct)).ToHttpResult())
            .RequirePermission("faktury.odczyt");
}

public sealed class InvoiceListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyFaktur(), ct)).ToHttpResult())
            .RequirePermission("faktury.odczyt");
}
