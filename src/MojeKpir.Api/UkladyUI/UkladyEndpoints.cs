using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.UkladyUI;

namespace MojeKpir.Api.UkladyUI;

public sealed record UtworzUkladRequest(string Zasob, string Zakres, string Nazwa, UkladModel Uklad, bool Aktywuj = true);

public sealed record ZmienUkladRequest(string Nazwa, UkladModel Uklad, int OczekiwanaWersja);

public sealed record ZresetujUkladRequest(string Zasob, string Zakres);

public sealed record PrzywrocWersjeRequest(int Numer);

public sealed record UdostepnijUkladRequest(bool Aktywuj = true);

public sealed class ListUkladyZasobyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("uklady/zasoby", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KatalogZasobowUkladow(), ct)).ToHttpResult())
            .RequirePermission("uklady.odczyt");
}

public sealed class ResolveUkladEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("uklady/rozwiaz", async ([FromQuery] string zasob, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RozwiazUklad(zasob), ct)).ToHttpResult())
            .RequirePermission("uklady.odczyt");
}

public sealed class ListUkladyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("uklady", async (string? zasob, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaUkladow(zasob), ct)).ToHttpResult())
            .RequirePermission("uklady.odczyt");
}

public sealed class GetUkladEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("uklady/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzUklad(id), ct)).ToHttpResult())
            .RequirePermission("uklady.odczyt");
}

public sealed class UkladHistoriaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("uklady/{id:guid}/historia", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new HistoriaUkladu(id), ct)).ToHttpResult())
            .RequirePermission("uklady.odczyt");
}

public sealed class CreateUkladEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("uklady", async (UtworzUkladRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzUklad(body.Zasob, body.Zakres, body.Nazwa, body.Uklad, body.Aktywuj), ct)).ToCreatedResult(u => $"/api/v1/uklady/{u.Id}"))
            .RequirePermission("uklady.preferencje");
}

public sealed class UpdateUkladEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("uklady/{id:guid}", async (Guid id, ZmienUkladRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienUklad(id, body.Nazwa, body.Uklad, body.OczekiwanaWersja), ct)).ToHttpResult())
            .RequirePermission("uklady.preferencje");
}

public sealed class ActivateUkladEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("uklady/{id:guid}/aktywuj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AktywujUklad(id), ct)).ToHttpResult())
            .RequirePermission("uklady.preferencje");
}

public sealed class ResetUkladEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("uklady/resetuj", async (ZresetujUkladRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZresetujUklad(body.Zasob, body.Zakres), ct)).ToHttpResult())
            .RequirePermission("uklady.preferencje");
}

public sealed class RestoreUkladVersionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("uklady/{id:guid}/przywroc", async (Guid id, PrzywrocWersjeRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzywrocWersjeUkladu(id, body.Numer), ct)).ToHttpResult())
            .RequirePermission("uklady.preferencje");
}

public sealed class ShareUkladEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("uklady/{id:guid}/udostepnij-firmie", async (Guid id, UdostepnijUkladRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UdostepnijUkladFirmie(id, body.Aktywuj), ct)).ToCreatedResult(u => $"/api/v1/uklady/{u.Id}"))
            .RequirePermission("uklady.preferencje");
}

public sealed class DeleteUkladEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("uklady/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunUklad(id), ct)).ToHttpResult())
            .RequirePermission("uklady.preferencje");
}
