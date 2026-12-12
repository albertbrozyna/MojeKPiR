using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Rodo;

namespace MojeKpir.Api.Backup;

public sealed record PotwierdzenieRequest(bool Potwierdzam);

public sealed record UsuniecieFirmyRequest(bool Potwierdzam, bool PotwierdzamPrzejecieObowiazku, Guid? KopiaId);

public sealed class MojeDaneOsoboweEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("rodo/moje-dane", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzMojeDaneOsobowe(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class AnonimizujMojeKontoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("rodo/konto/anonimizuj", async (PotwierdzenieRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnonimizujMojeKonto(body.Potwierdzam), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class DaneKontrahentaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("rodo/kontrahenci/{id:guid}/dane", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzDaneOsoboweKontrahenta(id), ct)).ToHttpResult())
            .RequirePermission("rodo.eksport");
}

public sealed class AnonimizujKontrahentaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("rodo/kontrahenci/{id:guid}/anonimizuj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnonimizujKontrahenta(id), ct)).ToHttpResult())
            .RequirePermission("rodo.anonimizuj");
}

public sealed class ZlecUsuniecieFirmyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("rodo/usuniecie-firmy", async (UsuniecieFirmyRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new ZlecUsuniecieFirmy(body.Potwierdzam, body.PotwierdzamPrzejecieObowiazku, body.KopiaId), ct);
                return wynik.IsSuccess ? Results.Accepted("/api/v1/rodo/usuniecie-firmy", wynik.Value) : wynik.ToHttpResult();
            })
            .Produces<UsuniecieFirmyOdpowiedz>(StatusCodes.Status202Accepted)
            .RequirePermission("usuniecie-firmy.zarzadzaj");
}

public sealed class AnulujUsuniecieFirmyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("rodo/usuniecie-firmy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnulujUsuniecieFirmy(), ct)).ToHttpResult())
            .RequirePermission("usuniecie-firmy.zarzadzaj");
}

public sealed class StanUsunieciaFirmyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("rodo/usuniecie-firmy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzStanUsunieciaFirmy(), ct)).ToHttpResult())
            .RequirePermission("usuniecie-firmy.zarzadzaj");
}
