using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Slowniki;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Slowniki;

public sealed class SearchSlownikiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("slowniki", async (string? q, bool? aktywne, bool? wbudowane, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajSlownikow(q, aktywne, wbudowane ?? true), ct)).ToHttpResult())
            .RequirePermission("slowniki.odczyt");
}

public sealed class CreateSlownikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("slowniki", async (SlownikDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzSlownik(body), ct)).ToCreatedResult(s => $"/api/v1/slowniki/{s.Id}"))
            .RequirePermission("slowniki.edycja");
}

public sealed class GetSlownikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("slowniki/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzSlownik(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<SlownikDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("slowniki.odczyt");
}

public sealed class UpdateSlownikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("slowniki/{id:guid}", async (Guid id, SlownikZmiana body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienSlownik(id, body), ct)).ToHttpResult())
            .RequirePermission("slowniki.edycja");
}

public sealed class DeactivateSlownikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("slowniki/{id:guid}/dezaktywuj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DezaktywujSlownik(id), ct)).ToHttpResult())
            .RequirePermission("slowniki.edycja");
}

public sealed class ActivateSlownikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("slowniki/{id:guid}/aktywuj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AktywujSlownik(id), ct)).ToHttpResult())
            .RequirePermission("slowniki.edycja");
}

public sealed class SlownikHistoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("slowniki/{id:guid}/historia", async (Guid id, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new HistoriaSlownika(id, limit), ct)).ToHttpResult())
            .RequirePermission("slowniki.odczyt");
}

public sealed class AddSlownikItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("slowniki/{id:guid}/pozycje", async (Guid id, PozycjaSlownikaDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DodajPozycjeSlownika(id, body), ct)).ToHttpResult())
            .RequirePermission("slowniki.edycja");
}

public sealed class UpdateSlownikItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("slowniki/{id:guid}/pozycje/{kodPozycji}", async (Guid id, string kodPozycji, PozycjaSlownikaZmiana body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienPozycjeSlownika(id, kodPozycji, body), ct)).ToHttpResult())
            .RequirePermission("slowniki.edycja");
}

public sealed class DeactivateSlownikItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("slowniki/{id:guid}/pozycje/{kodPozycji}/dezaktywuj", async (Guid id, string kodPozycji, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DezaktywujPozycjeSlownika(id, kodPozycji), ct)).ToHttpResult())
            .RequirePermission("slowniki.edycja");
}

public sealed class ActivateSlownikItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("slowniki/{id:guid}/pozycje/{kodPozycji}/aktywuj", async (Guid id, string kodPozycji, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AktywujPozycjeSlownika(id, kodPozycji), ct)).ToHttpResult())
            .RequirePermission("slowniki.edycja");
}

public sealed class ReorderSlownikItemsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("slowniki/{id:guid}/kolejnosc", async (Guid id, KolejnoscPozycji body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawKolejnoscPozycjiSlownika(id, body), ct)).ToHttpResult())
            .RequirePermission("slowniki.edycja");
}

/// <summary>Pozycje słownika po kodzie (firmy lub wbudowanego), przetłumaczone wg języka żądania — źródło list wyboru w SPA i innych modułach.</summary>
public sealed class SlownikItemsByCodeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("slowniki/{kod}/pozycje", async (string kod, bool? wszystkie, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PozycjeSlownika(kod, wszystkie ?? false), ct)).ToHttpResult())
            .RequirePermission("slowniki.odczyt");
}

public sealed class SlownikFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("slowniki/metadane-formularza", async (Guid? id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaSlownika(id), ct)).ToHttpResult())
            .RequirePermission("slowniki.odczyt");
}

public sealed class SlownikListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("slowniki/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListySlownikow(), ct)).ToHttpResult())
            .RequirePermission("slowniki.odczyt");
}
