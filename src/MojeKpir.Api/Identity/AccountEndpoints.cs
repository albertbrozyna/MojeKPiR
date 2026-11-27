using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Account;
using MojeKpir.Application.Identity.Passwords;
using MojeKpir.Application.Identity.Sessions;

namespace MojeKpir.Api.Identity;

public sealed class GetAccountEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("account", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzMojeKonto(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class ChangePasswordEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("account/change-password", async (ZmienHaslo command, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(command, ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class ChangeEmailEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("account/change-email", async (ZmienEmail command, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(command, ct)).Accepted())
            .RequireAuthorization();
}

public sealed class ConfirmEmailChangeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("account/confirm-email-change", async (PotwierdzZmianeEmaila command, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(command, ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class ListSessionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("account/sessions", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaMoichSesji(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed record RenameSessionRequest(string? Name);

public sealed class RenameSessionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPatch("account/sessions/{id:guid}", async (Guid id, RenameSessionRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new NazwijSesje(id, body.Name), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class RevokeSessionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("account/sessions/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OdwolajSesje(id), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class RevokeAllSessionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("account/sessions/revoke-all", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WylogujWszedzie(), ct)).ToHttpResult())
            .RequireAuthorization();
}
