using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Vat;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Vat;

public sealed class SearchVatEntriesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/zapisy", async (string? rejestr, string? status, string? miesiac, string? q, string? sort, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajZapisowVat(rejestr, status, miesiac, q, sort, limit, cursor), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetVatEntriesListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/zapisy/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyZapisowVat(), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetVatEntryFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/zapisy/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneUjeciaVat(), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetVatEntryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/zapisy/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzZapisVat(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var context = new ActionContext((await permissions.GetAsync(ct))?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<ZapisVatDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("vat.odczyt");
}

public sealed class AssignVatEntryPeriodEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("vat/zapisy/{id:guid}/ujecie", async (Guid id, UjecieZapisuVatDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UjmijZapisVat(id, body), ct)).ToHttpResult())
            .RequirePermission("vat.edycja");
}

public sealed record UzupelnienieEwidencjiVatBody(DateOnly Od, DateOnly Do);

public sealed class CompleteVatEntriesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("vat/zapisy/uzupelnij", async (UzupelnienieEwidencjiVatBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UzupelnijEwidencjeVat(body.Od, body.Do), ct)).ToHttpResult())
            .RequirePermission("vat.edycja");
}

public sealed class ListVatSettlementsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/rozliczenia", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new RozliczeniaVatRoku(rok), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetVatSettlementsListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/rozliczenia/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyRozliczenVat(), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetVatSettlementFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/rozliczenia/metadane-formularza", async (string? okres, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneRozliczeniaVat(okres), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetVatSettlementEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/rozliczenia/{okres}", async (string okres, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzRozliczenieVat(okres), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class PreviewVatSettlementEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("vat/rozliczenia/{okres}/przelicz", async (string okres, RozliczenieVatDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzRozliczenieVat(okres, body), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class ApproveVatSettlementEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("vat/rozliczenia/{okres}/zatwierdz", async (
                string okres, RozliczenieVatDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZatwierdzRozliczenieVat(okres, body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("vat.zatwierdz");
}

public sealed class GetVatExemptionLimitEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/limit-zwolnienia", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new StanLimituZwolnienia(rok), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}
