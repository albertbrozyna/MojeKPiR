using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Identity;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Ksef.Uzgodnienie;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ksef;

namespace MojeKpir.Api.Ksef;

// ---------- Różnice ----------

public sealed class ListKsefDifferencesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/uzgodnienie", async (
                DateOnly od, DateOnly @do, string? strona, string? stan, string? waga, string? regula, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajRoznicKsef(od, @do, strona, stan, waga, regula, limit, cursor), ct)).ToHttpResult())
            .Produces<CursorPage<RoznicaKsefDto>>().RequirePermission("ksef.odczyt");
}

public sealed class GetKsefReconciliationSummaryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/uzgodnienie/podsumowanie", async (DateOnly od, DateOnly @do, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PodsumujUzgodnienieKsef(od, @do), ct)).ToHttpResult())
            .Produces<UzgodnienieKsefDto>().RequirePermission("ksef.odczyt");
}

public sealed class GetKsefReconciliationFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/uzgodnienie/metadane", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneUzgodnieniaKsef(), ct)).ToHttpResult())
            .Produces<UzgodnienieMetadaneDto>().RequirePermission("ksef.odczyt");
}

public sealed class GetKsefReconciliationListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/uzgodnienie/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyRoznicKsef(), ct)).ToHttpResult())
            .Produces<ListMetadata>().RequirePermission("ksef.odczyt");
}

/// <summary>Identyfikator różnicy to tekst złożony z reguły i obiektów, a nie GUID wiersza.</summary>
public sealed class GetKsefDifferenceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/uzgodnienie/{id}", async (string id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
                await KsefPliki.ZAkcjamiAsync(await dispatcher.Send(new PobierzRozniceKsef(id), ct), actions, permissions, ct))
            .Produces<ResourceResponse<RoznicaKsefDto>>().RequirePermission("ksef.odczyt");
}

public sealed class ExplainKsefDifferenceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/uzgodnienie/{id}/wyjasnij", async (string id, WyjasnienieRoznicyDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WyjasnijRozniceKsef(id, body), ct)).ToHttpResult())
            .Produces<RoznicaKsefDto>().RequirePermission("ksef.uzgodnienia");
}

public sealed class ReopenKsefDifferenceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/uzgodnienie/{id}/cofnij", async (string id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new CofnijWyjasnienieKsef(id), ct)).ToHttpResult())
            .Produces<RoznicaKsefDto>().RequirePermission("ksef.uzgodnienia");
}

public sealed class LinkKsefPurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/zakupy/{id:guid}/powiaz", async (Guid id, PowiazFaktureKsefDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PowiazFaktureKsef(id, body.DokumentId), ct)).ToHttpResult())
            .Produces<FakturaZakupuKsefDto>().RequirePermission("ksef.import");
}

// ---------- Lista sprzedaży z KSeF ----------

public sealed class GetKsefSalesImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/sprzedaz/import", async (IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
                await KsefPliki.ZAkcjamiAsync(await dispatcher.Send(new PobierzImportKsef(ZakresImportuKsef.Sprzedaz), ct), actions, permissions, ct))
            .Produces<ResourceResponse<ImportKsefDto>>().RequirePermission("ksef.odczyt");
}

public sealed class ConfigureKsefSalesImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("ksef/sprzedaz/import", async (ImportSprzedazyKsefUstawienia body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawImportKsef(new ImportKsefUstawienia(body.Automatyczny, body.OdDnia, body.InterwalMinut), ZakresImportuKsef.Sprzedaz), ct)).ToHttpResult())
            .Produces<ImportKsefDto>().RequirePermission("ksef.import");
}

public sealed class RunKsefSalesImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/sprzedaz/import/uruchom", async ([FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UruchomImportKsef(ZakresImportuKsef.Sprzedaz) { IdempotencyKey = key }, ct)).ToHttpResult())
            .Produces<ImportKsefDto>().RequireRateLimiting(IdentityApiExtensions.HeavyPolicy).RequirePermission("ksef.import");
}
