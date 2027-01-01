using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Pojazdy;

namespace MojeKpir.Api.Pojazdy;

/// <summary>Umowa leasingu pojazdu z harmonogramem opłat i częścią będącą kosztem; bez umowy pole <c>umowa</c> jest puste.</summary>
public sealed class LeasingPojazduEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pojazdy/{id:guid}/leasing", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzLeasingPojazdu(id), ct)).ToHttpResult())
            .Produces<LeasingPojazduDto>()
            .RequirePermission("pojazdy.odczyt");
}

/// <summary>Zapisuje warunki umowy leasingu operacyjnego i zwraca wyliczony harmonogram.</summary>
public sealed class ZapiszLeasingPojazduEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("pojazdy/{id:guid}/leasing", async (Guid id, UmowaLeasinguDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZapiszLeasingPojazdu(id, body), ct)).ToHttpResult())
            .Produces<LeasingPojazduDto>()
            .RequirePermission("pojazdy.edycja");
}

/// <summary>Usuwa warunki umowy z karty pojazdu; zakupy i zapisy księgi zostają.</summary>
public sealed class UsunLeasingPojazduEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("pojazdy/{id:guid}/leasing", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunLeasingPojazdu(id), ct)).ToHttpResult())
            .RequirePermission("pojazdy.edycja");
}
