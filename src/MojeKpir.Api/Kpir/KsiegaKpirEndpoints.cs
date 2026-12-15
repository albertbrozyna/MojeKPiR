using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Kpir;

public sealed record KorektaTresciWpisuKpirBody(TrescWpisuKpirDto Tresc, string? Uzasadnienie);

public sealed record StornoWpisuKpirBody(DateOnly Data, string? Uzasadnienie);

public sealed record OdblokowanieOkresuKpirBody(string? Uzasadnienie);

/// <summary>Zapisy księgi roku (opcjonalnie miesiąca): zaksięgowane wg Lp, potem bufor.</summary>
public sealed class ListaWpisowKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/wpisy", async (int rok, int? miesiac, string? status, string? q, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaWpisowKpir(rok, miesiac, status, q, limit, cursor), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class UtworzWpisKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/wpisy", async (DaneWpisuKpirDto body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzWpisKpir(body) { IdempotencyKey = key }, ct)).ToCreatedResult(w => $"/api/v1/kpir/wpisy/{w.Id}"))
            .RequirePermission("kpir.edycja");
}

public sealed class PobierzWpisKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/wpisy/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzWpisKpir(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<WpisKpirDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("kpir.odczyt");
}

public sealed class ZmienWpisKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kpir/wpisy/{id:guid}", async (Guid id, DaneWpisuKpirDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienWpisKpir(id, body), ct)).ToHttpResult())
            .RequirePermission("kpir.edycja");
}

public sealed class UsunWpisKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("kpir/wpisy/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunWpisKpir(id), ct)).ToHttpResult())
            .RequirePermission("kpir.edycja");
}

public sealed class WersjeWpisuKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/wpisy/{id:guid}/wersje", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WersjeWpisuKpir(id), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class ZaksiegujWpisyKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/wpisy/zaksieguj", async (ZaksiegujWpisyKpir body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(body, ct)).ToHttpResult())
            .RequirePermission("kpir.ksieguj");
}

public sealed class KorektaTresciWpisuKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/wpisy/{id:guid}/korekta-tresci", async (Guid id, KorektaTresciWpisuKpirBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KorygujTrescWpisuKpir(id, body.Tresc, body.Uzasadnienie), ct)).ToHttpResult())
            .RequirePermission("kpir.korekty");
}

public sealed class StornoWpisuKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/wpisy/{id:guid}/storno", async (Guid id, StornoWpisuKpirBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new StornujWpisKpir(id, body.Data, body.Uzasadnienie), ct)).ToCreatedResult(w => $"/api/v1/kpir/wpisy/{w.Id}"))
            .RequirePermission("kpir.korekty");
}

public sealed class OkresyKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/okresy", async (int rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OkresyKpir(rok), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class ZamknijOkresKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/okresy/{rok:int}/{miesiac:int}/zamknij", async (int rok, int miesiac, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZamknijOkresKpir(rok, miesiac), ct)).ToHttpResult())
            .RequirePermission("kpir.okresy");
}

public sealed class ZablokujOkresKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/okresy/{rok:int}/{miesiac:int}/zablokuj", async (int rok, int miesiac, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZablokujOkresKpir(rok, miesiac), ct)).ToHttpResult())
            .RequirePermission("kpir.okresy");
}

public sealed class OdblokujOkresKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/okresy/{rok:int}/{miesiac:int}/odblokuj", async (int rok, int miesiac, OdblokowanieOkresuKpirBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OdblokujOkresKpir(rok, miesiac, body.Uzasadnienie), ct)).ToHttpResult())
            .RequirePermission("kpir.odblokuj");
}

/// <summary>Sumy kolumn kwotowych za miesiąc i narastająco (objaśnienie 19 wzoru).</summary>
public sealed class PodsumowanieKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/podsumowanie", async (string okres, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PodsumowanieKpir(okres), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}
