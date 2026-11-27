using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;

namespace MojeKpir.Extensibility.SampleModule;

public sealed class SampleEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("sample/ping", async (string text, IDispatcher dispatcher, IActionCatalog actions, CancellationToken ct) =>
        {
            var result = await dispatcher.Send(new PingSampleQuery(text), ct);
            return result.ToHttpResult(resource =>
                Results.Ok(new ResourceResponse<SampleResource>(resource, actions.For(resource, new ActionContext(new HashSet<string>())))));
        });
}
