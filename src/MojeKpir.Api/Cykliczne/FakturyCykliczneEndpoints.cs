using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Cykliczne;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Cykliczne;

public sealed class ListRecurringInvoicesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury-cykliczne", async (
                string? q, string? status, Guid? kontrahentId, string? sort, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajHarmonogramow(q, status, kontrahentId, sort, limit, cursor), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Odczyt);
}

public sealed class GetRecurringInvoiceListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury-cykliczne/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyHarmonogramow(), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Odczyt);
}

public sealed class GetRecurringInvoiceFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury-cykliczne/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneHarmonogramu(), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Odczyt);
}

public sealed class ListRecurringInvoiceVariablesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury-cykliczne/zmienne", async (string? jezyk, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ZmienneFakturyCyklicznej(jezyk), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Odczyt);
}

public sealed class DraftRecurringInvoiceFromInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury-cykliczne/z-faktury/{fakturaId:guid}", async (Guid fakturaId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new HarmonogramZFaktury(fakturaId), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Edycja);
}

public sealed class PreviewRecurringInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury-cykliczne/podglad", async (HarmonogramDane body, Guid? id, int? liczba, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PodgladHarmonogramu(body, id, liczba), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Odczyt);
}

public sealed class CreateRecurringInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury-cykliczne", async (HarmonogramDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzHarmonogram(body) { IdempotencyKey = key }, ct)).ToCreatedResult(h => $"/api/v1/faktury-cykliczne/{h.Id}"))
            .RequirePermission(CykliczneSupport.Edycja);
}

public sealed class GetRecurringInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury-cykliczne/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzHarmonogram(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var context = new ActionContext((await permissions.GetAsync(ct))?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<HarmonogramDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .Produces<ResourceResponse<HarmonogramDto>>().RequirePermission(CykliczneSupport.Odczyt);
}

public sealed class UpdateRecurringInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("faktury-cykliczne/{id:guid}", async (Guid id, HarmonogramDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienHarmonogram(id, body), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Edycja);
}

public sealed class DeleteRecurringInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("faktury-cykliczne/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunHarmonogram(id), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Edycja);
}

public sealed class ListRecurringInvoiceDatesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury-cykliczne/{id:guid}/terminy", async (Guid id, int? liczba, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new TerminyHarmonogramu(id, liczba), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Odczyt);
}

public sealed class SkipRecurringInvoiceDateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury-cykliczne/{id:guid}/terminy/{termin}/pomin", async (Guid id, DateOnly termin, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PominTerminHarmonogramu(id, termin, true), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Edycja);
}

public sealed class RestoreRecurringInvoiceDateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("faktury-cykliczne/{id:guid}/terminy/{termin}/pomin", async (Guid id, DateOnly termin, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PominTerminHarmonogramu(id, termin, false), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Edycja);
}

public sealed class ListRecurringInvoiceHistoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury-cykliczne/{id:guid}/historia", async (Guid id, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new HistoriaHarmonogramu(id, limit, cursor), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Odczyt);
}

public sealed class StartRecurringInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury-cykliczne/{id:guid}/uruchom", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UruchomHarmonogram(id), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Edycja);
}

public sealed class PauseRecurringInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury-cykliczne/{id:guid}/wstrzymaj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new WstrzymajHarmonogram(id), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Edycja);
}

/// <summary><see cref="Zalegle"/> — przygotuj szkice za terminy, które minęły w czasie przerwy.</summary>
public sealed record WznowienieDane(bool Zalegle = false);

public sealed class ResumeRecurringInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury-cykliczne/{id:guid}/wznow", async (Guid id, WznowienieDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WznowHarmonogram(id, body.Zalegle), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Edycja);
}

public sealed class PrepareRecurringInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury-cykliczne/{id:guid}/przygotuj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzygotujFaktureHarmonogramu(id), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Edycja);
}

public sealed record AutomatDane(string? Tryb, string? Odcisk);

public sealed class EnableRecurringInvoiceAutomationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury-cykliczne/{id:guid}/automat", async (Guid id, AutomatDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WlaczAutomatHarmonogramu(id, body.Tryb, body.Odcisk), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Automat);
}

public sealed class DisableRecurringInvoiceAutomationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("faktury-cykliczne/{id:guid}/automat", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WylaczAutomatHarmonogramu(id), ct)).ToHttpResult())
            .RequirePermission(CykliczneSupport.Edycja);
}
