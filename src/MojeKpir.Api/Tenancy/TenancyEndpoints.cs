using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy;

namespace MojeKpir.Api.Tenancy;

public sealed record CreateFirmRequest(string Nazwa);

public sealed record SwitchTenantRequest(Guid TenantId);

public sealed record ChangeMemberRolesRequest(IReadOnlyList<Guid> RoleIds);

public sealed record InviteRequest(string Email, Guid RolaId);

public sealed record CreateRoleRequest(string Nazwa, string? Opis, IReadOnlyList<string>? Uprawnienia, Guid? KopiaZ);

public sealed record UpdateRoleRequest(string Nazwa, string? Opis);

public sealed record SetPermissionsRequest(IReadOnlyList<string> Uprawnienia);

public sealed class CreateFirmEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("firmy", async (CreateFirmRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzFirme(body.Nazwa), ct)).ToCreatedResult(f => $"/api/v1/me/firmy/{f.Id}"))
            .RequireAuthorization();
}

public sealed class MyFirmsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("me/firmy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MojeFirmy(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class SwitchTenantEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/switch-tenant", async (SwitchTenantRequest body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new PrzelaczFirme(body.TenantId), ct)).ToHttpResult();
            })
            .RequireAuthorization();
}

public sealed class ListMembersEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("czlonkowie", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaCzlonkow(), ct)).ToHttpResult())
            .RequirePermission("czlonkowie.odczyt");
}

public sealed class ChangeMemberRolesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPatch("czlonkowie/{userId:guid}/role", async (Guid userId, ChangeMemberRolesRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienRoleCzlonka(userId, body.RoleIds), ct)).ToHttpResult())
            .RequirePermission("czlonkowie.przypisz-role");
}

public sealed class SuspendMemberEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("czlonkowie/{userId:guid}/zawies", async (Guid userId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZawiesCzlonka(userId), ct)).ToHttpResult())
            .RequirePermission("czlonkowie.zarzadzaj");
}

public sealed class RestoreMemberEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("czlonkowie/{userId:guid}/przywroc", async (Guid userId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzywrocCzlonka(userId), ct)).ToHttpResult())
            .RequirePermission("czlonkowie.zarzadzaj");
}

public sealed class RemoveMemberEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("czlonkowie/{userId:guid}", async (Guid userId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunCzlonka(userId), ct)).ToHttpResult())
            .RequirePermission("czlonkowie.zarzadzaj");
}

public sealed class LeaveFirmEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("czlonkowie/opusc", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OpuscFirme(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class AssignMemberRoleEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("czlonkowie/{userId:guid}/role/{rolaId:guid}", async (Guid userId, Guid rolaId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzypiszRoleCzlonkowi(userId, rolaId), ct)).ToHttpResult())
            .RequirePermission("czlonkowie.przypisz-role");
}

public sealed class RevokeMemberRoleEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("czlonkowie/{userId:guid}/role/{rolaId:guid}", async (Guid userId, Guid rolaId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OdbierzRoleCzlonkowi(userId, rolaId), ct)).ToHttpResult())
            .RequirePermission("czlonkowie.przypisz-role");
}

public sealed class ListInvitationsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zaproszenia", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaZaproszen(), ct)).ToHttpResult())
            .RequirePermission("czlonkowie.odczyt");
}

public sealed class InviteEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zaproszenia", async (InviteRequest body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZaprosCzlonka(body.Email, body.RolaId) { IdempotencyKey = key }, ct)).ToCreatedResult(z => $"/api/v1/zaproszenia/{z.Id}"))
            .RequirePermission("czlonkowie.zapros");
}

public sealed class CancelInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("zaproszenia/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnulujZaproszenie(id), ct)).ToHttpResult())
            .RequirePermission("czlonkowie.zapros");
}

public sealed class AcceptInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("me/zaproszenia/{token}/akceptuj", async (string token, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AkceptujZaproszenie(token), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class DeclineInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("me/zaproszenia/{token}/odrzuc", async (string token, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OdrzucZaproszenie(token), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class PermissionCatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("uprawnienia", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KatalogUprawnien(), ct)).ToHttpResult())
            .RequirePermission("role.odczyt");
}

public sealed class MyPermissionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("me/uprawnienia", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MojeUprawnienia(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class ListRolesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("role", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaRol(), ct)).ToHttpResult())
            .RequirePermission("role.odczyt");
}

public sealed class GetRoleEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("role/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzRole(id), ct)).ToHttpResult())
            .RequirePermission("role.odczyt");
}

public sealed class CreateRoleEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("role", async (CreateRoleRequest body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzRole(body.Nazwa, body.Opis, body.Uprawnienia, body.KopiaZ) { IdempotencyKey = key }, ct)).ToCreatedResult(r => $"/api/v1/role/{r.Id}"))
            .RequirePermission("role.utworz");
}

public sealed class UpdateRoleEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("role/{id:guid}", async (Guid id, UpdateRoleRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienRole(id, body.Nazwa, body.Opis), ct)).ToHttpResult())
            .RequirePermission("role.edytuj");
}

public sealed class DeleteRoleEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("role/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunRole(id), ct)).ToHttpResult())
            .RequirePermission("role.usun");
}

public sealed class SetRolePermissionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("role/{id:guid}/uprawnienia", async (Guid id, SetPermissionsRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzypiszUprawnieniaRoli(id, body.Uprawnienia), ct)).ToHttpResult())
            .RequirePermission("role.edytuj");
}

public sealed class AddRolePermissionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("role/{id:guid}/uprawnienia/{kod}", async (Guid id, [FromRoute] string kod, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DodajUprawnienieRoli(id, kod), ct)).ToHttpResult())
            .RequirePermission("role.edytuj");
}

public sealed class RemoveRolePermissionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("role/{id:guid}/uprawnienia/{kod}", async (Guid id, [FromRoute] string kod, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OdbierzUprawnienieRoli(id, kod), ct)).ToHttpResult())
            .RequirePermission("role.edytuj");
}
