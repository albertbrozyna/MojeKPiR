using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Biuro;

namespace MojeKpir.Api.Biuro;

public sealed record UtworzBiuroBody(string Nazwa);

public sealed record ZaprosOperatoraBody(string Email, string Rola, IReadOnlyList<Guid>? Grupy);

public sealed record ZmienOperatoraBody(string Rola, IReadOnlyList<Guid>? Grupy, bool Aktywny);

public sealed record GrupaBody(string Nazwa, string? Opis);

public sealed record CzlonkowieGrupyBody(IReadOnlyList<Guid> UserIds);

public sealed record ZadajPowiazanieBody(Guid TenantId);

public sealed record DostepKlientaBody(IReadOnlyList<WpisDostepuDto> Wpisy);

// ---------- Biuro ----------

public sealed class CreateOfficeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("biuro", async (UtworzBiuroBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzBiuro(body.Nazwa), ct)).ToCreatedResult(b => $"/api/v1/biuro/{b.Id}"))
            .RequireAuthorization();
}

public sealed class ListMyOfficesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("biuro", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MojeBiura(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class GetOfficeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("biuro/{biuroId:guid}", async (Guid biuroId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzBiuro(biuroId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.Odczyt);
}

public sealed class RenameOfficeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("biuro/{biuroId:guid}", async (Guid biuroId, UtworzBiuroBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienNazweBiura(biuroId, body.Nazwa), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.Zarzadzaj);
}

// ---------- Operatorzy i zaproszenia ----------

public sealed class ListOfficeMembersEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("biuro/{biuroId:guid}/czlonkowie", async (Guid biuroId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaCzlonkowBiura(biuroId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.CzlonkowieOdczyt);
}

public sealed class UpdateOfficeMemberEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("biuro/{biuroId:guid}/czlonkowie/{userId:guid}", async (Guid biuroId, Guid userId, ZmienOperatoraBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienCzlonkaBiura(biuroId, userId, body.Rola, body.Grupy, body.Aktywny), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.CzlonkowieZarzadzaj);
}

public sealed class RemoveOfficeMemberEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("biuro/{biuroId:guid}/czlonkowie/{userId:guid}", async (Guid biuroId, Guid userId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunCzlonkaBiura(biuroId, userId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.CzlonkowieZarzadzaj);
}

public sealed class ListOfficeInvitationsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("biuro/{biuroId:guid}/zaproszenia", async (Guid biuroId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaZaproszenBiura(biuroId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.CzlonkowieOdczyt);
}

public sealed class InviteOfficeMemberEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("biuro/{biuroId:guid}/zaproszenia", async (Guid biuroId, ZaprosOperatoraBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZaprosCzlonkaBiura(biuroId, body.Email, body.Rola, body.Grupy), ct))
                    .ToCreatedResult(z => $"/api/v1/biuro/{biuroId}/zaproszenia/{z.Id}"))
            .RequirePermission(BiuroUprawnienia.CzlonkowieZarzadzaj);
}

public sealed class CancelOfficeInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("biuro/{biuroId:guid}/zaproszenia/{zaproszenieId:guid}", async (Guid biuroId, Guid zaproszenieId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnulujZaproszenieBiura(biuroId, zaproszenieId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.CzlonkowieZarzadzaj);
}

public sealed class AcceptOfficeInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("me/zaproszenia-biura/{token}/akceptuj", async (string token, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AkceptujZaproszenieBiura(token), ct)).ToHttpResult())
            .RequireAuthorization();
}

// ---------- Grupy ----------

public sealed class ListOfficeGroupsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("biuro/{biuroId:guid}/grupy", async (Guid biuroId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaGrupBiura(biuroId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.GrupyOdczyt);
}

public sealed class CreateOfficeGroupEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("biuro/{biuroId:guid}/grupy", async (Guid biuroId, GrupaBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzGrupeBiura(biuroId, body.Nazwa, body.Opis), ct)).ToCreatedResult(g => $"/api/v1/biuro/{biuroId}/grupy/{g.Id}"))
            .RequirePermission(BiuroUprawnienia.GrupyZarzadzaj);
}

public sealed class UpdateOfficeGroupEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("biuro/{biuroId:guid}/grupy/{grupaId:guid}", async (Guid biuroId, Guid grupaId, GrupaBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienGrupeBiura(biuroId, grupaId, body.Nazwa, body.Opis), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.GrupyZarzadzaj);
}

public sealed class DeleteOfficeGroupEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("biuro/{biuroId:guid}/grupy/{grupaId:guid}", async (Guid biuroId, Guid grupaId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunGrupeBiura(biuroId, grupaId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.GrupyZarzadzaj);
}

public sealed class SetOfficeGroupMembersEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("biuro/{biuroId:guid}/grupy/{grupaId:guid}/czlonkowie", async (Guid biuroId, Guid grupaId, CzlonkowieGrupyBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawCzlonkowGrupyBiura(biuroId, grupaId, body.UserIds), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.GrupyZarzadzaj);
}

// ---------- Klienci: powiązania, macierz, widok zbiorczy, przełączanie ----------

public sealed class ListOfficeLinksEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("biuro/{biuroId:guid}/powiazania", async (Guid biuroId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaPowiazanBiura(biuroId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.KlienciOdczyt);
}

public sealed class RequestOfficeLinkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("biuro/{biuroId:guid}/powiazania", async (Guid biuroId, ZadajPowiazanieBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZadajPowiazanie(biuroId, body.TenantId), ct)).ToCreatedResult(p => $"/api/v1/biuro/{biuroId}/powiazania/{p.Id}"))
            .RequirePermission(BiuroUprawnienia.KlienciPowiazania);
}

public sealed class AcceptClientInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("biuro/{biuroId:guid}/powiazania/{powiazanieId:guid}/akceptuj", async (Guid biuroId, Guid powiazanieId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AkceptujZaproszenieKlienta(biuroId, powiazanieId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.KlienciPowiazania);
}

public sealed class RevokeOfficeLinkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("biuro/{biuroId:guid}/powiazania/{powiazanieId:guid}/odwolaj", async (Guid biuroId, Guid powiazanieId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OdwolajPowiazanieBiura(biuroId, powiazanieId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.KlienciPowiazania);
}

public sealed class GetAccessMatrixEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("biuro/{biuroId:guid}/macierz", async (Guid biuroId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzMacierzBiura(biuroId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.KlienciOdczyt);
}

public sealed class SetClientAccessEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("biuro/{biuroId:guid}/klienci/{tenantId:guid}/dostep", async (Guid biuroId, Guid tenantId, DostepKlientaBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawDostepKlienta(biuroId, tenantId, body.Wpisy), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.KlienciDostep);
}

public sealed class ClientsDashboardEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("biuro/{biuroId:guid}/klienci", async (Guid biuroId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KlienciBiura(biuroId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.KlienciOdczyt);
}

public sealed class SwitchToClientEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("biuro/{biuroId:guid}/klienci/{tenantId:guid}/przelacz", async (Guid biuroId, Guid tenantId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzelaczNaKlienta(biuroId, tenantId), ct)).ToHttpResult())
            .RequirePermission(BiuroUprawnienia.KlienciPrzelacz);
}
