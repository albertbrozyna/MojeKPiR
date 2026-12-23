using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Rozrachunki;

public sealed class SearchSettlementsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("rozrachunki", async (string? rodzaj, bool? otwarte, bool? przeterminowane, Guid? kontrahentId, Guid? dokumentId, string? q, string? sort, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajRozrachunkow(q, rodzaj, otwarte, przeterminowane, kontrahentId, dokumentId, sort, limit, cursor), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class GetSettlementsListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("rozrachunki/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyRozrachunkow(), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class GetSettlementFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("rozrachunki/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneRozrachunku(), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class GetSettlementBalancesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("rozrachunki/salda", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SaldaRozrachunkow(null), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class GetSettlementEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("rozrachunki/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzRozrachunek(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var context = new ActionContext((await permissions.GetAsync(ct))?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<RozrachunekDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class CreateSettlementEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("rozrachunki", async (RozrachunekDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DodajRozrachunek(body) { IdempotencyKey = key }, ct)).ToCreatedResult(r => $"/api/v1/rozrachunki/{r.Id}"))
            .RequirePermission("platnosci.edycja");
}

public sealed class CancelSettlementEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("rozrachunki/{id:guid}/anuluj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnulujRozrachunek(id), ct)).ToHttpResult())
            .RequirePermission("platnosci.edycja");
}

public sealed record UzupelnienieRozrachunkowBody(DateOnly Od, DateOnly Do);

public sealed class CompleteSettlementsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("rozrachunki/uzupelnij", async (UzupelnienieRozrachunkowBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UzupelnijRozrachunki(body.Od, body.Do), ct)).ToHttpResult())
            .RequirePermission("platnosci.edycja");
}

public sealed record KompensataBody(Guid NaleznoscId, Guid ZobowiazanieId, DateOnly? Data, decimal? Kwota, string? Opis);

public sealed class OffsetSettlementsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("rozrachunki/kompensata", async (KompensataBody body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KompensujRozrachunki(body.NaleznoscId, body.ZobowiazanieId, body.Data, body.Kwota, body.Opis) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("platnosci.edycja");
}

public sealed class GetContractorBalanceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kontrahenci/{id:guid}/saldo", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SaldaRozrachunkow(id), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class SearchPaymentsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("platnosci", async (string? kierunek, bool? nierozliczone, DateOnly? dataOd, DateOnly? dataDo, Guid? kontrahentId, string? q, string? sort, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajPlatnosci(q, kierunek, nierozliczone, dataOd, dataDo, kontrahentId, sort, limit, cursor), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class GetPaymentsListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("platnosci/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyPlatnosci(), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class GetPaymentFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("platnosci/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadanePlatnosci(), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class GetPaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("platnosci/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzPlatnosc(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var context = new ActionContext((await permissions.GetAsync(ct))?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<PlatnoscDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class RegisterPaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("platnosci", async (PlatnoscDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZarejestrujPlatnosc(body) { IdempotencyKey = key }, ct)).ToCreatedResult(p => $"/api/v1/platnosci/{p.Id}"))
            .RequirePermission("platnosci.edycja");
}

public sealed class AllocatePaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("platnosci/{id:guid}/alokacje", async (Guid id, AlokacjaDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzypiszPlatnosc(id, body), ct)).ToHttpResult())
            .RequirePermission("platnosci.edycja");
}

public sealed class DeallocatePaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("platnosci/{id:guid}/alokacje/{rozrachunekId:guid}", async (Guid id, Guid rozrachunekId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CofnijPrzypisanie(id, rozrachunekId), ct)).ToHttpResult())
            .RequirePermission("platnosci.edycja");
}

public sealed record AnulowaniePlatnosciBody(string? Powod);

public sealed class CancelPaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("platnosci/{id:guid}/anuluj", async (Guid id, AnulowaniePlatnosciBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnulujPlatnosc(id, body.Powod), ct)).ToHttpResult())
            .RequirePermission("platnosci.edycja");
}
