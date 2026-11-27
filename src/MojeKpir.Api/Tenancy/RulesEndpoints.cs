using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Api.Tenancy;

public sealed class GetRulesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("reguly", async (DateOnly? data, string? prefiks, IDispatcher dispatcher, CancellationToken ct) =>
                data is null
                    ? Error.Validation("validation.failed", "Dane wejściowe są niepoprawne.", new Dictionary<string, string[]> { ["data"] = ["Parametr data (RRRR-MM-DD) jest wymagany."] }).ToProblem()
                    : (await dispatcher.Send(new PobierzRegulyNaDzien(data.Value, prefiks), ct)).ToHttpResult())
            .RequirePermission("reguly.odczyt");
}

public sealed class GetRuleHistoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("reguly/{klucz}/historia", async (string klucz, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzHistorieReguly(klucz), ct)).ToHttpResult())
            .RequirePermission("reguly.odczyt");
}

public sealed class GetRuleCatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("reguly/katalog", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KatalogKluczyRegul(), ct)).ToHttpResult())
            .RequirePermission("reguly.odczyt");
}
