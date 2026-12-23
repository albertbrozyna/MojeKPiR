using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Rozrachunki;

namespace MojeKpir.Api.Rozrachunki;

public sealed class SearchFxDifferencesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("roznice-kursowe", async (DateOnly? dataOd, DateOnly? dataDo, Guid? platnoscId, Guid? rozrachunekId, string? rodzaj, string? sort, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajRoznicKursowych(dataOd, dataDo, platnoscId, rozrachunekId, rodzaj, sort, limit, cursor), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class GetFxDifferencesListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("roznice-kursowe/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyRoznicKursowych(), ct)).ToHttpResult())
            .RequirePermission("rozrachunki.odczyt");
}

public sealed class RecalculateFxDifferencesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("roznice-kursowe/przelicz", async (PrzeliczRozniceKursowe body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(body, ct)).ToHttpResult())
            .RequirePermission("platnosci.edycja");
}
