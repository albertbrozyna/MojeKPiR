using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.KursyWalut;

namespace MojeKpir.Api.KursyWalut;

/// <summary>Ostatni kurs średni NBP opublikowany przed dniem (surowy fakt; bez interpretacji VAT/PIT — ADR-059).</summary>
public sealed class GetKursWalutyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kursy-walut", async (string? waluta, DateOnly? data, string? tabela, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzKursWaluty(waluta, data, tabela), ct)).ToHttpResult())
            .RequirePermission("kursy-walut.odczyt");
}
