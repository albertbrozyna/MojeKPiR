using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Webhooki;

namespace MojeKpir.Api.Webhooki;

public sealed class ListWebhookEventTypesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("webhooki/typy-zdarzen", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KatalogZdarzenWebhookow(), ct)).ToHttpResult())
            .RequirePermission("webhooki.odczyt");
}

public sealed class ListWebhooksEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("webhooki", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaWebhookow(), ct)).ToHttpResult())
            .RequirePermission("webhooki.odczyt");
}

public sealed class GetWebhookEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("webhooki/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzWebhook(id), ct)).ToHttpResult())
            .RequirePermission("webhooki.odczyt");
}

public sealed class CreateWebhookEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("webhooki", async (WebhookDane body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new UtworzWebhook(body), ct)).ToCreatedResult(w => $"/api/v1/webhooki/{w.Subskrypcja.Id}");
            })
            .RequirePermission("webhooki.zarzadzanie");
}

public sealed class UpdateWebhookEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("webhooki/{id:guid}", async (Guid id, WebhookDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienWebhook(id, body), ct)).ToHttpResult())
            .RequirePermission("webhooki.zarzadzanie");
}

public sealed class DeleteWebhookEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("webhooki/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunWebhook(id), ct)).ToHttpResult())
            .RequirePermission("webhooki.zarzadzanie");
}

public sealed class RotateWebhookSecretEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("webhooki/{id:guid}/rotacja-sekretu", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new RotujSekretWebhooka(id), ct)).ToHttpResult();
            })
            .RequirePermission("webhooki.zarzadzanie");
}

public sealed class PingWebhookEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("webhooki/{id:guid}/ping", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PingWebhooka(id), ct)).ToHttpResult())
            .RequirePermission("webhooki.zarzadzanie");
}

public sealed class ListWebhookDeliveriesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("webhooki/{id:guid}/dostawy", async (Guid id, string? status, DateTimeOffset? przed, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaDostawWebhooka(id, status, przed, limit ?? 50), ct)).ToHttpResult())
            .RequirePermission("webhooki.odczyt");
}

public sealed class RetryWebhookDeliveryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("webhooki/{id:guid}/dostawy/{dostawaId:guid}/ponow", async (Guid id, Guid dostawaId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PonowDostaweWebhooka(id, dostawaId), ct)).ToHttpResult(d => Results.Accepted(null, d)))
            .RequirePermission("webhooki.zarzadzanie");
}
