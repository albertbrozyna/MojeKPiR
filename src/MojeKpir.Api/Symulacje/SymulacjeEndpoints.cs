using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Symulacje;

namespace MojeKpir.Api.Symulacje;

/// <summary>Zapytanie bez skutków ubocznych; POST ze względu na liczbę założeń (ADR-110).</summary>
public sealed class SymulujZakupEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("symulacje/zakup", async (ZalozeniaZakupu body, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new SymulujZakup(body), ct)).ToHttpResult())
            .Produces<SymulacjaZakupuDto>()
            .RequirePermission("pit.odczyt");
}

public sealed class MetadaneSymulacjiZakupuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("symulacje/zakup/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneSymulacjiZakupu(), ct)).ToHttpResult())
            .Produces<MetadaneSymulacjiZakupuDto>()
            .RequirePermission("pit.odczyt");
}
