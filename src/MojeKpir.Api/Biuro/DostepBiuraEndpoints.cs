using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Biuro;

namespace MojeKpir.Api.Biuro;

public sealed record ZaprosBiuroBody(Guid BiuroId, IReadOnlyList<Guid> RolaIds);

public sealed record SufitRolBody(IReadOnlyList<Guid> RolaIds);

public sealed record ZaprosKlientaBody(string Email);

/// <summary>Strona FIRMY klienta (kontekst tenanta, tylko właściciel): zgoda, sufit ról, odwołanie dostępu biura, dziennik dostępu i zaproszenia klientów.</summary>
public sealed class ListClientOfficeLinksEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("dostep-biura/powiazania", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaPowiazanFirmy(), ct)).ToHttpResult())
            .RequirePermission("dostep-biura.odczyt");
}

public sealed class InviteOfficeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("dostep-biura/powiazania", async (ZaprosBiuroBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZaprosBiuro(body.BiuroId, body.RolaIds), ct)).ToCreatedResult(p => $"/api/v1/dostep-biura/powiazania/{p.Id}"))
            .RequirePermission("dostep-biura.zarzadzaj");
}

public sealed class ApproveOfficeLinkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("dostep-biura/powiazania/{powiazanieId:guid}/zatwierdz", async (Guid powiazanieId, SufitRolBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZatwierdzPowiazanie(powiazanieId, body.RolaIds), ct)).ToHttpResult())
            .RequirePermission("dostep-biura.zarzadzaj");
}

public sealed class SetOfficeLinkRolesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("dostep-biura/powiazania/{powiazanieId:guid}/role", async (Guid powiazanieId, SufitRolBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawSufitRolPowiazania(powiazanieId, body.RolaIds), ct)).ToHttpResult())
            .RequirePermission("dostep-biura.zarzadzaj");
}

public sealed class RevokeClientOfficeLinkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("dostep-biura/powiazania/{powiazanieId:guid}/odwolaj", async (Guid powiazanieId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OdwolajPowiazanieFirmy(powiazanieId), ct)).ToHttpResult())
            .RequirePermission("dostep-biura.zarzadzaj");
}

public sealed class OfficeAccessLogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("dostep-biura/dziennik", async (long? przedSeq, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DziennikDostepuBiura(przedSeq, limit ?? 50), ct)).ToHttpResult())
            .RequirePermission("dostep-biura.odczyt");
}

public sealed class InviteClientUserEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("klienci-firmy/zaproszenia", async (ZaprosKlientaBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZaprosKlientaFirmy(body.Email), ct)).ToCreatedResult(z => $"/api/v1/zaproszenia/{z.Id}"))
            .RequirePermission("klienci-firmy.zapros");
}
