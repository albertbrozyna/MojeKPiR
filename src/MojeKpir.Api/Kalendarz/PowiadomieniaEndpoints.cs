using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kalendarz;

namespace MojeKpir.Api.Kalendarz;

public sealed class ListNotificationsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("powiadomienia", async (bool? tylkoNieprzeczytane, DateTimeOffset? przed, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaPowiadomien(tylkoNieprzeczytane ?? false, przed, limit ?? 50), ct)).ToHttpResult())
            .RequirePermission("powiadomienia.odczyt");
}

public sealed class CountUnreadNotificationsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("powiadomienia/liczba-nieprzeczytanych", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new LiczbaNieprzeczytanychPowiadomien(), ct)).ToHttpResult())
            .RequirePermission("powiadomienia.odczyt");
}

public sealed class ListNotificationChannelsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("powiadomienia/kanaly", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KanalyPowiadomien(), ct)).ToHttpResult())
            .RequirePermission("powiadomienia.odczyt");
}

public sealed class GetNotificationPreferencesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("powiadomienia/preferencje", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzPreferencjePowiadomien(), ct)).ToHttpResult())
            .RequirePermission("powiadomienia.odczyt");
}

public sealed class SetNotificationPreferencesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("powiadomienia/preferencje", async (PreferencjePowiadomienDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawPreferencjePowiadomien(body), ct)).ToHttpResult())
            .RequirePermission("powiadomienia.odczyt");
}

public sealed class MarkAllNotificationsReadEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("powiadomienia/przeczytane", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OznaczWszystkiePowiadomieniaPrzeczytane(), ct)).ToHttpResult())
            .RequirePermission("powiadomienia.odczyt");
}

public sealed class MarkNotificationReadEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("powiadomienia/{id:guid}/przeczytane", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OznaczPowiadomieniePrzeczytane(id), ct)).ToHttpResult())
            .RequirePermission("powiadomienia.odczyt");
}

public sealed class DeleteNotificationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("powiadomienia/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunPowiadomienie(id), ct)).ToHttpResult())
            .RequirePermission("powiadomienia.odczyt");
}
