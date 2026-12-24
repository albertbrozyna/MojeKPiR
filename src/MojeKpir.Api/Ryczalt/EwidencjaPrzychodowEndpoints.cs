using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Ryczalt;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Ryczalt;

public sealed record StornoWpisuEwidencjiBody(DateOnly Data, string? Uzasadnienie);

public sealed record OtwarcieOkresuEwidencjiBody(string? Uzasadnienie);

/// <summary>Zapisy ewidencji przychodów roku (opcjonalnie miesiąca): zaksięgowane wg Lp, potem szkice.</summary>
public sealed class ListaEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ewidencja-przychodow", async (int? rok, int? miesiac, string? status, string? q, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaEwidencji(rok, miesiac, status, q, limit, cursor), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}

public sealed class MetadaneListyEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ewidencja-przychodow/metadane-listy", async (int? rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyEwidencji(rok), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}

public sealed class MetadaneWpisuEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ewidencja-przychodow/metadane-formularza", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneWpisuEwidencji(naDzien), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}

public sealed class DodajWpisEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ewidencja-przychodow", async (WpisEwidencjiDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DodajWpisEwidencji(body) { IdempotencyKey = key }, ct)).ToCreatedResult(w => $"/api/v1/ewidencja-przychodow/{w.Id}"))
            .RequirePermission("ryczalt.edycja");
}

public sealed class PobierzWpisEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ewidencja-przychodow/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzWpisEwidencji(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var context = new ActionContext((await permissions.GetAsync(ct))?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<WpisEwidencjiDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("ryczalt.odczyt");
}

public sealed class ZmienWpisEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("ewidencja-przychodow/{id:guid}", async (Guid id, WpisEwidencjiDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienWpisEwidencji(id, body), ct)).ToHttpResult())
            .RequirePermission("ryczalt.edycja");
}

public sealed class UsunWpisEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("ewidencja-przychodow/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunWpisEwidencji(id), ct)).ToHttpResult())
            .RequirePermission("ryczalt.edycja");
}

public sealed class ZaksiegujEwidencjeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ewidencja-przychodow/zaksieguj", async (ZaksiegujEwidencje body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(body, ct)).ToHttpResult())
            .RequirePermission("ryczalt.ksieguj");
}

public sealed class StornoWpisuEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ewidencja-przychodow/{id:guid}/storno", async (Guid id, StornoWpisuEwidencjiBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new StornujWpisEwidencji(id, body.Data, body.Uzasadnienie), ct)).ToCreatedResult(w => $"/api/v1/ewidencja-przychodow/{w.Id}"))
            .RequirePermission("ryczalt.ksieguj");
}

public sealed class OkresyEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ewidencja-przychodow/okresy", async (int? rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OkresyEwidencji(rok), ct)).ToHttpResult())
            .RequirePermission("ryczalt.odczyt");
}

public sealed class ZamknijOkresEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ewidencja-przychodow/okresy/{rok:int}/{miesiac:int}/zamknij", async (int rok, int miesiac, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZamknijOkresEwidencji(rok, miesiac), ct)).ToHttpResult())
            .RequirePermission("ryczalt.okresy");
}

public sealed class OtworzOkresEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ewidencja-przychodow/okresy/{rok:int}/{miesiac:int}/otworz", async (int rok, int miesiac, OtwarcieOkresuEwidencjiBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OtworzOkresEwidencji(rok, miesiac, body.Uzasadnienie), ct)).ToHttpResult())
            .RequirePermission("ryczalt.okresy");
}
