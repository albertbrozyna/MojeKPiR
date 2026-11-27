using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Admin;
using MojeKpir.Application.Security;

namespace MojeKpir.Api.Tenancy;

public sealed record VerifyAuditRequest(long? OdSeq, long? DoSeq);

public sealed record RotateDekRequest(Guid? TenantId);

public sealed class ListAuditEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("audyt", async (
                DateTimeOffset? od, DateTimeOffset? @do, Guid? aktor, string? akcja, string? typZasobu, string? idZasobu, long? kursor, int? limit,
                IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaAudytu(od, @do, aktor, akcja, typZasobu, idZasobu, kursor, limit ?? 50), ct)).ToHttpResult())
            .RequirePermission("audyt.przegladaj");
}

public sealed class GetAuditEntryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("audyt/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzWpisAudytu(id), ct)).ToHttpResult())
            .RequirePermission("audyt.przegladaj");
}

public sealed class VerifyAuditEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("audyt/weryfikacja", async ([FromBody] VerifyAuditRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WeryfikujAudyt(body?.OdSeq, body?.DoSeq), ct)).ToHttpResult())
            .RequirePermission("audyt.weryfikuj");
}

public sealed class RotateDekEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("admin/klucze/rotacja-dek", async (RotateDekRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RotujDekTenanta(body.TenantId), ct)).ToHttpResult())
            .RequireAuthorization()
            .WithMetadata(new RequireInstanceAdminMetadata());
}
