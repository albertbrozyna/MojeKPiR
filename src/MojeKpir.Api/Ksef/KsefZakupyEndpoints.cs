using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Identity;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Tenancy.Abstractions;

namespace MojeKpir.Api.Ksef;

// ---------- Pobieranie ----------

public sealed class GetKsefPurchaseImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/zakupy/import", async (IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) => await KsefPliki.ZAkcjamiAsync(await dispatcher.Send(new PobierzImportKsef(), ct), actions, permissions, ct))
            .Produces<ResourceResponse<ImportKsefDto>>().RequirePermission("ksef.odczyt");
}

public sealed class ConfigureKsefPurchaseImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("ksef/zakupy/import", async (ImportKsefUstawienia body, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UstawImportKsef(body), ct)).ToHttpResult())
            .Produces<ImportKsefDto>().RequirePermission("ksef.import");
}

public sealed class RunKsefPurchaseImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/zakupy/import/uruchom", async ([FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UruchomImportKsef { IdempotencyKey = key }, ct)).ToHttpResult())
            .Produces<ImportKsefDto>().RequireRateLimiting(IdentityApiExtensions.HeavyPolicy).RequirePermission("ksef.import");
}

public sealed class GetKsefPurchasesFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/zakupy/metadane", async (Guid? id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneZakupowKsef(id), ct)).ToHttpResult())
            .Produces<KsefZakupyMetadaneDto>().RequirePermission("ksef.odczyt");
}

public sealed class GetKsefPurchasesListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/zakupy/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyZakupowKsef(), ct)).ToHttpResult())
            .Produces<ListMetadata>().RequirePermission("ksef.odczyt");
}

// ---------- Faktury ----------

public sealed class ListKsefPurchasesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/zakupy", async (
                string? status, string? srodowisko, string? fraza, DateOnly? od, DateOnly? @do, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajZakupowKsef(status, srodowisko, fraza, od, @do, limit, cursor), ct)).ToHttpResult())
            .Produces<CursorPage<FakturaZakupuKsefDto>>().RequirePermission("ksef.odczyt");
}

public sealed class GetKsefPurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/zakupy/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) => await KsefPliki.ZAkcjamiAsync(await dispatcher.Send(new PobierzZakupKsef(id), ct), actions, permissions, ct))
            .Produces<ResourceResponse<FakturaZakupuKsefDto>>().RequirePermission("ksef.odczyt");
}

public sealed class DownloadKsefPurchaseXmlEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/zakupy/{id:guid}/xml", async (Guid id, HttpContext http, IDispatcher dispatcher, CancellationToken ct) => KsefPliki.Xml(http, await dispatcher.Send(new PobierzPlikZakupuKsef(id), ct)))
            .RequirePermission("ksef.odczyt");
}

public sealed class ImportKsefPurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/zakupy/{id:guid}/importuj", async (
                Guid id, ImportFakturyKsefDane? body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZaimportujFaktureKsef(id, body ?? new ImportFakturyKsefDane()) { IdempotencyKey = key }, ct)).ToHttpResult())
            .Produces<WynikImportuKsefDto>().RequirePermission("ksef.import");
}

public sealed class SkipKsefPurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/zakupy/{id:guid}/pomin", async (Guid id, PominFaktureKsefDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PominFaktureKsef(id, body.Powod), ct)).ToHttpResult())
            .Produces<FakturaZakupuKsefDto>().RequirePermission("ksef.import");
}

public sealed class RestoreKsefPurchaseEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/zakupy/{id:guid}/przywroc", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PrzywrocFaktureKsef(id), ct)).ToHttpResult())
            .Produces<FakturaZakupuKsefDto>().RequirePermission("ksef.import");
}

public sealed class RetryKsefPurchaseFileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/zakupy/{id:guid}/pobierz-plik", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PonowPlikFakturyKsef(id), ct)).ToHttpResult())
            .Produces<FakturaZakupuKsefDto>().RequirePermission("ksef.import");
}
