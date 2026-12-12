using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Akcje;

namespace MojeKpir.Api.Akcje;

public sealed record DostosowanieAkcjiRequest(string Zakres, string TypZasobu, string KodAkcji, DostosowanieAkcjiDane Dane);

public sealed class ActionCatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("akcje/katalog", async (string? typZasobu, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KatalogAkcji(typZasobu), ct)).ToHttpResult())
            .RequirePermission("akcje.odczyt");
}

public sealed class ListActionCustomizationsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("akcje/dostosowania", async (string? typZasobu, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaDostosowanAkcji(typZasobu), ct)).ToHttpResult())
            .RequirePermission("akcje.odczyt");
}

public sealed class CreateActionCustomizationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("akcje/dostosowania", async (DostosowanieAkcjiRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzDostosowanieAkcji(body.Zakres, body.TypZasobu, body.KodAkcji, body.Dane), ct))
                    .ToCreatedResult(d => $"/api/v1/akcje/dostosowania/{d.Id}"))
            .RequirePermission("akcje.preferencje");
}

public sealed class UpdateActionCustomizationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("akcje/dostosowania/{id:guid}", async (Guid id, DostosowanieAkcjiDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienDostosowanieAkcji(id, body), ct)).ToHttpResult())
            .RequirePermission("akcje.preferencje");
}

public sealed class DeleteActionCustomizationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("akcje/dostosowania/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunDostosowanieAkcji(id), ct)).ToHttpResult())
            .RequirePermission("akcje.preferencje");
}

public sealed class ListCustomActionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("akcje/wlasne", async (string? typZasobu, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaAkcjiWlasnych(typZasobu), ct)).ToHttpResult())
            .RequirePermission("akcje.dostosowanie");
}

public sealed class GetCustomActionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("akcje/wlasne/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzAkcjeWlasna(id), ct)).ToHttpResult())
            .RequirePermission("akcje.dostosowanie");
}

public sealed class CreateCustomActionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("akcje/wlasne", async (AkcjaWlasnaDane body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new UtworzAkcjeWlasna(body), ct)).ToCreatedResult(a => $"/api/v1/akcje/wlasne/{a.Akcja.Id}");
            })
            .RequirePermission("akcje.dostosowanie");
}

public sealed class UpdateCustomActionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("akcje/wlasne/{id:guid}", async (Guid id, AkcjaWlasnaDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienAkcjeWlasna(id, body), ct)).ToHttpResult())
            .RequirePermission("akcje.dostosowanie");
}

public sealed class DeleteCustomActionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("akcje/wlasne/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunAkcjeWlasna(id), ct)).ToHttpResult())
            .RequirePermission("akcje.dostosowanie");
}

public sealed class RotateCustomActionSecretEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("akcje/wlasne/{id:guid}/rotacja-sekretu", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new RotujSekretAkcjiWlasnej(id), ct)).ToHttpResult();
            })
            .RequirePermission("akcje.dostosowanie");
}

public sealed class RunCustomActionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("akcje/wlasne/{id:guid}/uruchom", async (Guid id, string? zasobId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UruchomAkcjeWlasna(id, zasobId), ct)).ToHttpResult(w => Results.Accepted(null, w)))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("akcje.uruchamianie");
}
