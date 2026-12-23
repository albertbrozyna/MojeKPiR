using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kalendarz;

namespace MojeKpir.Api.Kalendarz;

public sealed record UstawZrodloTerminowBody(string Kod, bool Wlaczone);

public sealed class GetCalendarEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kalendarz", async (DateOnly dataOd, DateOnly dataDo, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PodgladKalendarza(dataOd, dataDo), ct)).ToHttpResult())
            .RequirePermission("kalendarz.odczyt");
}

public sealed class ListDeadlineSourcesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kalendarz/zrodla", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaZrodelTerminow(), ct)).ToHttpResult())
            .RequirePermission("kalendarz.odczyt");
}

public sealed class SetDeadlineSourceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kalendarz/zrodla", async (UstawZrodloTerminowBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawZrodloTerminow(body.Kod, body.Wlaczone), ct)).ToHttpResult())
            .RequirePermission("kalendarz.zarzadzanie");
}

public sealed record OznaczTerminBody(string Id, bool Wykonany);

public sealed class MarkDeadlineEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kalendarz/wykonane", async (OznaczTerminBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OznaczTerminKalendarza(body.Id, body.Wykonany), ct)).ToHttpResult())
            .RequirePermission("kalendarz.zarzadzanie");
}

public sealed class ExportCalendarEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kalendarz/eksport.ics", async (DateOnly dataOd, DateOnly dataDo, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var plik = await dispatcher.Send(new EksportKalendarza(dataOd, dataDo), ct);
                return plik.IsFailure ? plik.ToHttpResult() : Results.File(plik.Value.Tresc, plik.Value.TypTresci, plik.Value.Nazwa);
            })
            .RequirePermission("kalendarz.odczyt");
}

public sealed class ListOwnDeadlinesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kalendarz/terminy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaTerminowWlasnych(), ct)).ToHttpResult())
            .RequirePermission("kalendarz.odczyt");
}

public sealed class GetOwnDeadlineEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kalendarz/terminy/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzTerminWlasny(id), ct)).ToHttpResult())
            .RequirePermission("kalendarz.odczyt");
}

public sealed class CreateOwnDeadlineEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kalendarz/terminy", async (TerminWlasnyDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzTerminWlasny(body), ct)).ToCreatedResult(t => $"/api/v1/kalendarz/terminy/{t.Id}"))
            .RequirePermission("kalendarz.zarzadzanie");
}

public sealed class UpdateOwnDeadlineEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kalendarz/terminy/{id:guid}", async (Guid id, TerminWlasnyDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienTerminWlasny(id, body), ct)).ToHttpResult())
            .RequirePermission("kalendarz.zarzadzanie");
}

public sealed class DeleteOwnDeadlineEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("kalendarz/terminy/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunTerminWlasny(id), ct)).ToHttpResult())
            .RequirePermission("kalendarz.zarzadzanie");
}

public sealed class CompleteOwnDeadlineEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kalendarz/terminy/{id:guid}/ukoncz", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UkonczTerminWlasny(id), ct)).ToHttpResult())
            .RequirePermission("kalendarz.zarzadzanie");
}
