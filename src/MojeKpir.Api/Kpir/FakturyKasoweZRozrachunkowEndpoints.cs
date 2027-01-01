using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kpir;

namespace MojeKpir.Api.Kpir;

public sealed class PropozycjeFakturKasowychEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/faktury-kasowe/z-rozrachunkow", async (int rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PropozycjeFakturKasowych(rok), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class PrzepiszFakturyKasoweEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/faktury-kasowe/z-rozrachunkow", async (PrzepiszFakturyKasowe body, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(body, ct)).ToHttpResult())
            .RequirePermission("kpir.ewidencje");
}
