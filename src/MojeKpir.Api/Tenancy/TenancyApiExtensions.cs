using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;

namespace MojeKpir.Api.Tenancy;

/// <summary>Metadane endpointu: wymagane uprawnienie (podwójna kontrola: endpoint + <c>AuthorizationBehavior</c>).</summary>
public sealed record RequirePermissionMetadata(string Code);

public static class TenancyApiExtensions
{
    public static RouteHandlerBuilder RequirePermission(this RouteHandlerBuilder builder, string code) =>
        builder.RequireAuthorization().WithMetadata(new RequirePermissionMetadata(code));

    /// <summary>Po uwierzytelnieniu przenosi tenanta (claim <c>tid</c>) i użytkownika do <see cref="ITenantContext"/> (źródło filtra EF i RLS).</summary>
    public static WebApplication UseTenantContext(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            var current = context.RequestServices.GetRequiredService<ICurrentUser>();
            // Zasoby BIURA (ADR-063) nie należą do żadnego tenanta: kontekst tenanta z tokenu jest tu pomijany, aby operator pracujący
            // „w imieniu klienta” nie zapisał zdarzeń biura (ani audytu) do łańcucha firmy klienta i nie czytał niczego przez RLS tenanta.
            var tenantId = IsOfficeRoute(context.Request.Path) ? null : current.TenantId;
            context.RequestServices.GetRequiredService<ITenantContext>().Set(tenantId, current.UserId);
            await next(context);
        });
        return app;
    }

    private static bool IsOfficeRoute(PathString path) =>
        path.StartsWithSegments("/api/v1/biuro", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/api/v1/me/zaproszenia-biura", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/bff/biuro", StringComparison.OrdinalIgnoreCase);
}
