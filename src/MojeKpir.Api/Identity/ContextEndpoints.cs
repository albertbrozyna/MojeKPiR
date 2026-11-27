using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Navigation;

namespace MojeKpir.Api.Identity;

public sealed class UserContextEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("me/kontekst", async (IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new KontekstUzytkownika(), ct)).ToHttpResult();
            })
            .RequireAuthorization();
}

public sealed class NavigationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("me/nawigacja", async (IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new NawigacjaUzytkownika(), ct)).ToHttpResult();
            })
            .RequireAuthorization();
}
