using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Api.Ksef;

// ---------- Faktury offline ----------

public sealed class GetOfflineProposalEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}/ksef/offline", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PropozycjaOffline(id), ct)).ToHttpResult())
            .Produces<PropozycjaOfflineDto>().RequirePermission("ksef.odczyt");
}

public sealed class IssueInvoiceOfflineEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury/{id:guid}/ksef/wystaw-offline", async (
                Guid id, WystawienieOfflineDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WystawFaktureOffline(id, body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .Produces<FakturaOfflineDto>().RequirePermission("ksef.wysylka");
}

public sealed class ListOfflineInvoicesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/offline", async (string? status, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajFakturOffline(status, limit, cursor), ct)).ToHttpResult())
            .Produces<CursorPage<FakturaOfflineDto>>().RequirePermission("ksef.odczyt");
}

public sealed class GetOfflineInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/offline/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
                await KsefPliki.ZAkcjamiAsync(await dispatcher.Send(new PobierzFaktureOffline(id), ct), actions, permissions, ct))
            .Produces<ResourceResponse<FakturaOfflineDto>>().RequirePermission("ksef.odczyt");
}

public sealed class OfflineTechnicalCorrectionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/offline/{id:guid}/korekta-techniczna", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new KorektaTechnicznaKsef(id), ct)).ToHttpResult())
            .Produces<FakturaOfflineDto>().RequirePermission("ksef.wysylka");
}

public sealed class ResendOfflineInvoiceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/offline/{id:guid}/doslij-ponownie", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new DoslijPonownieKsef(id), ct)).ToHttpResult())
            .Produces<FakturaOfflineDto>().RequirePermission("ksef.wysylka");
}

// ---------- Ustawienia ----------

public sealed class GetOfflineStateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/offline/stan", async (IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
                await KsefPliki.ZAkcjamiAsync(await dispatcher.Send(new PobierzStanOffline(), ct), actions, permissions, ct))
            .Produces<ResourceResponse<StanOfflineDto>>().RequirePermission("ksef.odczyt");
}

public sealed class GetOfflineMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/offline/metadane", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneOffline(), ct)).ToHttpResult())
            .Produces<KsefOfflineMetadaneDto>().RequirePermission("ksef.odczyt");
}

public sealed class GetOfflineListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/offline/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneOffline(), ct)).Map(m => m.Faktury).ToHttpResult())
            .Produces<ListMetadata>().RequirePermission("ksef.odczyt");
}

public sealed class SetOfflineCertificateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("ksef/offline/certyfikat", async (CertyfikatOfflineDane body, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UstawCertyfikatOffline(body), ct)).ToHttpResult())
            .Produces<StanOfflineDto>().WithMetadata(new RequestSizeLimitAttribute(256 * 1024)).RequirePermission("ksef.konfiguracja");
}

public sealed class DeleteOfflineCertificateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("ksef/offline/certyfikat", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunCertyfikatOffline(), ct)).ToHttpResult())
            .RequirePermission("ksef.konfiguracja");
}

public sealed class ListKsefOutagesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/offline/komunikaty", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new KomunikatyKsef(), ct)).ToHttpResult())
            .Produces<IReadOnlyList<KomunikatKsefDto>>().RequirePermission("ksef.odczyt");
}

public sealed class GetKsefOutageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/offline/komunikaty/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
                await KsefPliki.ZAkcjamiAsync(await dispatcher.Send(new PobierzKomunikatKsef(id), ct), actions, permissions, ct))
            .Produces<ResourceResponse<KomunikatKsefDto>>().RequirePermission("ksef.odczyt");
}

public sealed class RecordKsefOutageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/offline/komunikaty", async (KomunikatKsefDane body, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new WprowadzKomunikatKsef(body), ct)).ToHttpResult())
            .Produces<KomunikatKsefDto>().RequirePermission("ksef.konfiguracja");
}

public sealed class EndKsefOutageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/offline/komunikaty/{id:guid}/zakoncz", async (Guid id, KoniecKomunikatuDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZakonczKomunikatKsef(id, body), ct)).ToHttpResult())
            .Produces<KomunikatKsefDto>().RequirePermission("ksef.konfiguracja");
}

public sealed class CancelKsefOutageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/offline/komunikaty/{id:guid}/uniewaznij", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UniewaznijKomunikatKsef(id), ct)).ToHttpResult())
            .Produces<KomunikatKsefDto>().RequirePermission("ksef.konfiguracja");
}
