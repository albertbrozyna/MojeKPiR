using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kpir;

namespace MojeKpir.Api.Kpir;

/// <summary>Wzór KPiR obowiązujący w dniu (dane reguły <c>kpir.wzor</c>, etap 07a-0).</summary>
public sealed class GetWzorKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/wzor", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzWzorKpir(naDzien), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

/// <summary>Słowniki KPiR obowiązujące w dniu: podstawy dowodu wewnętrznego, przyczyny spisu z natury, terminy zapisów.</summary>
public sealed class GetSlownikiKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/slowniki", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzSlownikiKpir(naDzien), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}
