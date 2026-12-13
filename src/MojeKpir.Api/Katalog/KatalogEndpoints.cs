using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Katalog;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Katalog;

public sealed class SearchKatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("katalog", async (
                string? q, string? rodzaj, string? jednostka, string? stawkaVat, bool? zarchiwizowane, string? sort, int? limit, string? cursor,
                HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new SzukajPozycjiKatalogu(q, rodzaj, jednostka, stawkaVat, zarchiwizowane ?? false, sort, limit, cursor, PolaWlasne.CustomFieldQueryParser.Parse(http.Request.Query)), ct)).ToHttpResult())
            .RequirePermission("katalog.odczyt");
}

public sealed class CreateKatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("katalog", async (PozycjaKataluguDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzPozycjeKatalogu(body) { IdempotencyKey = key }, ct)).ToCreatedResult(p => $"/api/v1/katalog/{p.Id}"))
            .RequirePermission("katalog.edycja");
}

public sealed class GetKatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("katalog/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzPozycjeKatalogu(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<PozycjaKataloguDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("katalog.odczyt");
}

public sealed class UpdateKatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("katalog/{id:guid}", async (Guid id, PozycjaKataluguDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienPozycjeKatalogu(id, body), ct)).ToHttpResult())
            .RequirePermission("katalog.edycja");
}

public sealed class ArchiveKatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("katalog/{id:guid}/archiwizuj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ArchiwizujPozycjeKatalogu(id), ct)).ToHttpResult())
            .RequirePermission("katalog.edycja");
}

public sealed class RestoreKatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("katalog/{id:guid}/przywroc", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzywrocPozycjeKatalogu(id), ct)).ToHttpResult())
            .RequirePermission("katalog.edycja");
}

public sealed class KatalogHistoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("katalog/{id:guid}/historia", async (Guid id, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new HistoriaPozycjiKatalogu(id, limit), ct)).ToHttpResult())
            .RequirePermission("katalog.odczyt");
}

public sealed class KatalogUnitsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("katalog/jednostki", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SlownikJednostekKatalogu(), ct)).ToHttpResult())
            .RequirePermission("katalog.odczyt");
}

public sealed class KatalogFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("katalog/metadane-formularza", async (Guid? id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaKatalogu(id), ct)).ToHttpResult())
            .RequirePermission("katalog.odczyt");
}

public sealed class KatalogListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("katalog/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyKatalogu(), ct)).ToHttpResult())
            .RequirePermission("katalog.odczyt");
}
