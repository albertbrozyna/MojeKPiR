using MojeKpir.Api.Bff;
using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Biuro;

namespace MojeKpir.Api.Biuro;

/// <summary>Przełączenie operatora biura na firmę klienta w sesji cookie (BFF): te same sprawdzenia co <c>PrzelaczNaKlienta</c>, aktywny tenant trafia do sesji.</summary>
internal static class BiuroBffEndpoints
{
    public static WebApplication MapBiuroBffEndpoints(this WebApplication app)
    {
        app.MapPost("/bff/biuro/{biuroId:guid}/klienci/{tenantId:guid}/przelacz", async (Guid biuroId, Guid tenantId, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                var result = await dispatcher.Send(new BffPrzelaczNaKlienta(biuroId, tenantId), ct);
                if (result.IsFailure)
                {
                    return result.Error.ToProblem();
                }

                if (result.Value.Handle is { } handle)
                {
                    http.Response.Cookies.Append(SessionCookieDefaults.CookieName, handle, new CookieOptions
                    {
                        HttpOnly = true,
                        Secure = true,
                        SameSite = SameSiteMode.Strict,
                        Path = "/",
                        IsEssential = true,
                    });
                }

                return Results.Ok(new { authenticated = true, tenantId = result.Value.TenantId });
            })
            .RequireAuthorization();
        return app;
    }
}
