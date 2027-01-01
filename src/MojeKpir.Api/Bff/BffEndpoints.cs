using Microsoft.AspNetCore.Antiforgery;
using MojeKpir.Api.Identity;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Bff;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Api.Endpoints;

namespace MojeKpir.Api.Bff;

public sealed record BffLoginRequest(string Email, string Password);

public sealed record BffMfaRequest(string MfaToken, string Code);

public sealed record BffStepUpRequest(string? Code, string? Password);

public sealed record BffSwitchTenantRequest(Guid TenantId);

/// <summary>
/// Endpointy BFF (<c>/bff/*</c>, ADR-042): sesja cookie <c>__Host-mkp_session</c> (<c>HttpOnly; Secure; SameSite=Strict; Path=/</c>),
/// uchwyt trafia wyłącznie do nagłówka Set-Cookie — nigdy do treści odpowiedzi; stan zmieniający wymaga nagłówka <c>X-CSRF</c>.
/// </summary>
internal static class BffEndpoints
{
    public static WebApplication MapBffEndpoints(this WebApplication app)
    {
        var bff = app.MapGroup("/bff");

        bff.MapGet("csrf", (HttpContext http, IAntiforgery antiforgery) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                var tokens = antiforgery.GetAndStoreTokens(http);
                return Results.Ok(new { headerName = SessionCookieDefaults.CsrfHeader, token = tokens.RequestToken });
            })
            .AllowAnonymous();

        bff.MapPost("login", async (BffLoginRequest body, IDispatcher dispatcher, IdentityRateLimiter limiter, HttpContext http, CancellationToken ct) =>
            {
                if (!limiter.TryAcquire("login", body.Email ?? string.Empty))
                {
                    return AuthSupport.TooManyRequests();
                }

                return ToResult(await dispatcher.Send(new BffZaloguj(body.Email!, body.Password!), ct), http);
            })
            .AllowAnonymous()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);

        bff.MapPost("login/mfa", async (BffMfaRequest body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                ToResult(await dispatcher.Send(new BffZalogujDrugiCzynnik(body.MfaToken, body.Code), ct), http))
            .AllowAnonymous()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);

        bff.MapPost("step-up", async (BffStepUpRequest body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                ToResult(await dispatcher.Send(new BffStepUp(body.Code, body.Password), ct), http))
            .RequireAuthorization()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);

        bff.MapPost("switch-tenant", async (BffSwitchTenantRequest body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                ToResult(await dispatcher.Send(new BffPrzelaczFirme(body.TenantId), ct), http))
            .RequireAuthorization();

        bff.MapPost("logout", async (IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var result = await dispatcher.Send(new Wyloguj(), ct);
                http.Response.Cookies.Delete(SessionCookieDefaults.CookieName, CookieOptions());

                // Bez "storage": wygląd aplikacji wybrany na tym komputerze ma zostać.
                http.Response.Headers["Clear-Site-Data"] = "\"cache\"";
                return result.ToHttpResult();
            })
            .RequireAuthorization();

        return app;
    }

    private static CookieOptions CookieOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
    };

    private static IResult ToResult(Result<BffSessionOutcome> result, HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (result.IsFailure)
        {
            return result.Error.ToProblem();
        }

        if (result.Value.Handle is { } handle)
        {
            http.Response.Cookies.Append(SessionCookieDefaults.CookieName, handle, CookieOptions());
            return Results.Ok(new { authenticated = true, tenantId = result.Value.TenantId });
        }

        return Results.Ok(new { authenticated = false, mfaRequired = true, mfaToken = result.Value.MfaToken });
    }
}
