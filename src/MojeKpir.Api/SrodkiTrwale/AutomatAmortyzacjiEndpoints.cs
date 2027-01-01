using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.SrodkiTrwale;

namespace MojeKpir.Api.SrodkiTrwale;

/// <summary>Czy odpisy za poprzedni miesiąc nalicza zadanie w tle.</summary>
public sealed class PobierzAutomatAmortyzacjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("srodki-trwale/automat", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzAutomatAmortyzacji(), ct)).ToHttpResult())
            .Produces<AutomatAmortyzacjiDto>()
            .RequirePermission("srodki-trwale.odczyt");
}

public sealed class UstawAutomatAmortyzacjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("srodki-trwale/automat", async (AutomatAmortyzacjiDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawAutomatAmortyzacji(body.Wlaczony), ct)).ToHttpResult())
            .Produces<AutomatAmortyzacjiDto>()
            .RequirePermission("srodki-trwale.amortyzacja");
}
