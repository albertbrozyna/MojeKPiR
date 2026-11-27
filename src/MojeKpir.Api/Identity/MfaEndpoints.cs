using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Mfa;
using MojeKpir.Application.Tenancy.ApiKeys;

namespace MojeKpir.Api.Identity;

public sealed record CodeRequest(string Code);

public sealed record MfaLoginRequest(string MfaToken, string Code);

public sealed record StepUpRequest(string? Code, string? Password);

public sealed record CreateApiKeyRequest(string Nazwa, IReadOnlyList<string> Uprawnienia, int DniWaznosci);

public sealed class LoginMfaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/login/mfa", async (MfaLoginRequest body, IDispatcher dispatcher, TimeProvider time, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new ZalogujDrugiCzynnik(body.MfaToken, body.Code), ct)).ToTokenResult(time, http))
            .AllowAnonymous()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);
}

public sealed class StepUpEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/step-up", async (StepUpRequest body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new StepUp(body.Code, body.Password), ct)).ToHttpResult();
            })
            .RequireAuthorization()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);
}

public sealed class MfaStatusEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("account/mfa", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzStatusMfa(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class MfaSetupEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("account/mfa/setup", async (IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new RozpocznijKonfiguracjeMfa(), ct)).ToHttpResult();
            })
            .RequireAuthorization();
}

public sealed class MfaConfirmEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("account/mfa/confirm", async (CodeRequest body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new PotwierdzMfa(body.Code), ct)).ToHttpResult();
            })
            .RequireAuthorization()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);
}

public sealed class MfaDisableEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("account/mfa", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WylaczMfa(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class MfaRecoveryCodesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("account/mfa/recovery-codes", async (IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new WygenerujKodyOdzyskiwania(), ct)).ToHttpResult();
            })
            .RequireAuthorization();
}

public sealed class ListApiKeysEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("klucze-api", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaKluczyApi(), ct)).ToHttpResult())
            .RequirePermission("klucze-api.odczyt");
}

public sealed class CreateApiKeyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("klucze-api", async (CreateApiKeyRequest body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new UtworzKluczApi(body.Nazwa, body.Uprawnienia, body.DniWaznosci), ct))
                    .ToCreatedResult(k => $"/api/v1/klucze-api/{k.Klucz.Id}");
            })
            .RequirePermission("klucze-api.zarzadzaj");
}

public sealed class RevokeApiKeyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("klucze-api/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OdwolajKluczApi(id), ct)).ToHttpResult())
            .RequirePermission("klucze-api.zarzadzaj");
}
