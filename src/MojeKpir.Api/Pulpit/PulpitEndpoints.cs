using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Pulpit;

namespace MojeKpir.Api.Pulpit;

public sealed class GetPulpitEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("me/pulpit", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzPulpit(), ct)).ToHttpResult())
            .RequireAuthorization();
}
