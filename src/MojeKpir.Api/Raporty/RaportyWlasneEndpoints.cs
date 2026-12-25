using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Raporty;

namespace MojeKpir.Api.Raporty;

public sealed record UtworzRaportRequest(string Zakres, IReadOnlyDictionary<string, string> Nazwa, IReadOnlyDictionary<string, string>? Opis, DefinicjaRaportu Definicja);

public sealed record ZmienRaportRequest(IReadOnlyDictionary<string, string> Nazwa, IReadOnlyDictionary<string, string>? Opis, DefinicjaRaportu Definicja, int OczekiwanaWersja);

public sealed record PrzywrocRaportRequest(int Numer);

public sealed record PodgladRaportuRequest(DefinicjaRaportu Definicja, IReadOnlyDictionary<string, string?>? Parametry);

public sealed class ZrodlaRaportowEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("raporty/zrodla", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ZrodlaRaportow(), ct)).ToHttpResult())
            .Produces<ZrodlaRaportowDto>().RequirePermission("raporty.odczyt");
}

public sealed class ListRaportyWlasneEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("raporty/definicje", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaRaportowWlasnych(), ct)).ToHttpResult())
            .Produces<IReadOnlyList<RaportWlasnyDto>>().RequirePermission("raporty.odczyt");
}

public sealed class GetRaportWlasnyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("raporty/definicje/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzRaportWlasny(id), ct)).ToHttpResult())
            .Produces<RaportWlasnyDto>().RequirePermission("raporty.odczyt");
}

public sealed class HistoriaRaportuWlasnegoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("raporty/definicje/{id:guid}/historia", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new HistoriaRaportuWlasnego(id), ct)).ToHttpResult())
            .Produces<IReadOnlyList<RaportWersjaDto>>().RequirePermission("raporty.odczyt");
}

public sealed class PodgladRaportuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("raporty/definicje/podglad", async (PodgladRaportuRequest body, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
                return (await dispatcher.Send(new PodgladRaportu(body.Definicja, body.Parametry), ct)).ToHttpResult();
            })
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .Produces<PodgladRaportuDto>().RequirePermission(RaportyWlasneSupport.UprawnienieWlasne);
}

public sealed class CreateRaportWlasnyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("raporty/definicje", async (UtworzRaportRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzRaportWlasny(body.Zakres, new RaportWlasnyDane(body.Nazwa, body.Opis, body.Definicja)), ct)).ToCreatedResult(r => $"/api/v1/raporty/definicje/{r.Id}"))
            .Produces<RaportWlasnyDto>(StatusCodes.Status201Created).RequirePermission(RaportyWlasneSupport.UprawnienieWlasne);
}

public sealed class UpdateRaportWlasnyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("raporty/definicje/{id:guid}", async (Guid id, ZmienRaportRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienRaportWlasny(id, new RaportWlasnyDane(body.Nazwa, body.Opis, body.Definicja), body.OczekiwanaWersja), ct)).ToHttpResult())
            .Produces<RaportWlasnyDto>().RequirePermission(RaportyWlasneSupport.UprawnienieWlasne);
}

public sealed class RestoreRaportWlasnyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("raporty/definicje/{id:guid}/przywroc", async (Guid id, PrzywrocRaportRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzywrocWersjeRaportu(id, body.Numer), ct)).ToHttpResult())
            .Produces<RaportWlasnyDto>().RequirePermission(RaportyWlasneSupport.UprawnienieWlasne);
}

public sealed class ShareRaportWlasnyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("raporty/definicje/{id:guid}/udostepnij", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UdostepnijRaportFirmie(id), ct)).ToCreatedResult(r => $"/api/v1/raporty/definicje/{r.Id}"))
            .Produces<RaportWlasnyDto>(StatusCodes.Status201Created).RequirePermission(RaportyWlasneSupport.UprawnienieFirmowe);
}

public sealed class DeleteRaportWlasnyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("raporty/definicje/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunRaportWlasny(id), ct)).ToHttpResult())
            .RequirePermission(RaportyWlasneSupport.UprawnienieWlasne);
}
