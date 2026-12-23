using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Dokumenty;

public sealed record AnulowanieZakupuBody(string? Powod);

public sealed class SearchPurchasesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zakupy", async (
                string? q, string? status, string? typ, DateOnly? dataOd, DateOnly? dataDo, Guid? kontrahentId, string? sort, int? limit, string? cursor,
                HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new SzukajZakupow(q, status, typ, dataOd, dataDo, kontrahentId, sort, limit, cursor, PolaWlasne.CustomFieldQueryParser.Parse(http.Request.Query)), ct)).ToHttpResult())
            .RequirePermission("zakupy.odczyt");
}

public sealed class CreatePurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zakupy", async (DokumentZakupuDane body, string? typ, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzZakup(body, typ) { IdempotencyKey = key }, ct)).ToCreatedResult(d => $"/api/v1/zakupy/{d.Id}"))
            .RequirePermission("zakupy.edycja");
}

public sealed class PreviewPurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zakupy/przelicz", async (DokumentZakupuDane body, Guid? id, string? typ, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzeliczZakup(body, id, typ), ct)).ToHttpResult())
            .RequirePermission("zakupy.odczyt");
}

public sealed class GetPurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zakupy/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzZakup(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<DokumentZakupuDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("zakupy.odczyt");
}

public sealed class UpdatePurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("zakupy/{id:guid}", async (Guid id, DokumentZakupuDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienZakup(id, body), ct)).ToHttpResult())
            .RequirePermission("zakupy.edycja");
}

public sealed class DeletePurchaseDraftEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("zakupy/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunSzkicZakupu(id), ct)).ToHttpResult())
            .RequirePermission("zakupy.edycja");
}

public sealed class ConfirmNotDuplicatePurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zakupy/{id:guid}/nie-duplikat", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OznaczNieDuplikat(id), ct)).ToHttpResult())
            .RequirePermission("zakupy.edycja");
}

public sealed class ApprovePurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zakupy/{id:guid}/zatwierdz", async (Guid id, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZatwierdzZakup(id) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("zakupy.zatwierdz");
}

public sealed class CancelPurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zakupy/{id:guid}/anuluj", async (Guid id, AnulowanieZakupuBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnulujZakup(id, body.Powod), ct)).ToHttpResult())
            .RequirePermission("zakupy.zatwierdz");
}

public sealed class PurchaseHistoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zakupy/{id:guid}/historia", async (Guid id, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new HistoriaZakupu(id, limit), ct)).ToHttpResult())
            .RequirePermission("zakupy.odczyt");
}

public sealed class PurchaseFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zakupy/metadane-formularza", async (Guid? id, DateOnly? naDzien, string? typ, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaZakupu(id, naDzien, typ), ct)).ToHttpResult())
            .RequirePermission("zakupy.odczyt");
}

public sealed class PurchaseListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zakupy/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyZakupow(), ct)).ToHttpResult())
            .RequirePermission("zakupy.odczyt");
}

public sealed class ListCostCategoriesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kategorie-kosztow", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaKategoriiKosztow(naDzien), ct)).ToHttpResult())
            .RequirePermission("zakupy.odczyt");
}

public sealed class CostCategoryFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kategorie-kosztow/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneKategoriiKosztu(), ct)).ToHttpResult())
            .RequirePermission("zakupy.odczyt");
}

public sealed class CreateCostCategoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kategorie-kosztow", async (KategoriaKosztuDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzKategorieKosztu(body), ct)).ToCreatedResult(k => $"/api/v1/kategorie-kosztow/{k.Id}"))
            .RequirePermission("kategorie-kosztow.zarzadzaj");
}

public sealed class UpdateCostCategoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kategorie-kosztow/{id:guid}", async (Guid id, KategoriaKosztuDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienKategorieKosztu(id, body), ct)).ToHttpResult())
            .RequirePermission("kategorie-kosztow.zarzadzaj");
}

public sealed class RestoreCostCategoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("kategorie-kosztow/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzywrocKategorieKosztu(id), ct)).ToHttpResult())
            .RequirePermission("kategorie-kosztow.zarzadzaj");
}
