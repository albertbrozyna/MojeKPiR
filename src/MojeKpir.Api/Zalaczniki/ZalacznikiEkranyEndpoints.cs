using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Zalaczniki;

namespace MojeKpir.Api.Zalaczniki;

public sealed class GetZalacznikiListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zalaczniki/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyZalacznikow(), ct)).ToHttpResult())
            .Produces<ListMetadata>()
            .RequirePermission("zalaczniki.odczyt");
}

public sealed class GetKandydaciListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zalaczniki/retencja/kandydaci/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyKandydatow(), ct)).ToHttpResult())
            .Produces<ListMetadata>()
            .RequirePermission("zalaczniki.usun");
}

/// <summary>Karta załącznika z <c>_actions</c> (zasób surowy pozostaje pod <c>GET /zalaczniki/{id}</c>).</summary>
public sealed class GetKartaZalacznikaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zalaczniki/{id:guid}/karta", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzKarteZalacznika(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var context = new ActionContext((await permissions.GetAsync(ct))?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<KartaZalacznikaDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .Produces<ResourceResponse<KartaZalacznikaDto>>()
            .RequirePermission("zalaczniki.odczyt");
}
