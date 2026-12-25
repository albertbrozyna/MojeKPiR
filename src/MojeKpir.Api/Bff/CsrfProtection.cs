using Microsoft.AspNetCore.Antiforgery;
using MojeKpir.Application.Security;

namespace MojeKpir.Api.Bff;

/// <summary>
/// CSRF dla sesji cookie (ADR-042): metody zmieniające stan wymagają ważnego tokenu antiforgery w nagłówku <c>X-CSRF</c>
/// (double-submit z ciasteczkiem <c>__Host-mkp_csrf</c>). Żądania Bearer/ApiKey (bez ciasteczek sesji) nie podlegają kontroli.
/// </summary>
internal static class CsrfProtection
{
    public static WebApplication UseCsrfProtection(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            var viaCookieSession = context.User.FindFirst(SessionCookieDefaults.ChannelClaim)?.Value == "cookie";
            if (viaCookieSession && !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method)
                && !HttpMethods.IsOptions(context.Request.Method) && !HttpMethods.IsTrace(context.Request.Method))
            {
                var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
                if (!await antiforgery.IsRequestValidAsync(context))
                {
                    context.RequestServices.GetRequiredService<IZdarzeniaBezpieczenstwa>()
                        .Zglos(ZdarzenieBezpieczenstwa.CsrfOdrzucony, "csrf.niepoprawny", context.Request.Method);
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/problem+json";
                    await context.Response.WriteAsJsonAsync(new { status = 403, title = "Brak lub niepoprawny token CSRF.", code = "csrf.niepoprawny" });
                    return;
                }
            }

            await next(context);
        });
        return app;
    }
}
