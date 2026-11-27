using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;

namespace MojeKpir.Api.Tenancy;

/// <summary>Metadane endpointu: wymagane uprawnienie (podwójna kontrola: endpoint + <c>AuthorizationBehavior</c>).</summary>
public sealed record RequirePermissionMetadata(string Code);

internal static class TenancyApiExtensions
{
    public static RouteHandlerBuilder RequirePermission(this RouteHandlerBuilder builder, string code) =>
        builder.RequireAuthorization().WithMetadata(new RequirePermissionMetadata(code));

    /// <summary>Po uwierzytelnieniu przenosi tenanta (claim <c>tid</c>) i użytkownika do <see cref="ITenantContext"/> (źródło filtra EF i RLS).</summary>
    public static WebApplication UseTenantContext(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            var current = context.RequestServices.GetRequiredService<ICurrentUser>();
            context.RequestServices.GetRequiredService<ITenantContext>().Set(current.TenantId, current.UserId);
            await next(context);
        });
        return app;
    }
}
