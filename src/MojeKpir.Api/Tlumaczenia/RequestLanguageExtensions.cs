using System.Globalization;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Api.Tlumaczenia;

public static class RequestLanguageExtensions
{
    /// <summary>
    /// Ustala język żądania (ADR-064) i zapisuje go w <see cref="ICurrentLanguage"/> (scoped): <c>Accept-Language</c> (pierwszy dostępny język wg wagi q)
    /// → preferencja konta → język firmy → domyślny. Ładuje też nadpisania tłumaczeń firmy. Po <c>UseTenantContext</c>. Nigdy nie kończy żądania błędem.
    /// </summary>
    public static WebApplication UseRequestLanguage(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            var sp = context.RequestServices;
            var catalog = sp.GetRequiredService<TranslationCatalog>();
            var current = sp.GetRequiredService<CurrentLanguage>();
            var tenant = sp.GetRequiredService<ITenantContext>().Current;
            var user = sp.GetRequiredService<ICurrentUser>().UserId;
            var ct = context.RequestAborted;

            var fromHeader = AcceptLanguage.Parse(context.Request.Headers.AcceptLanguage.ToString()).Select(catalog.Resolve).FirstOrDefault(l => l is not null);
            if (fromHeader is not null)
            {
                current.Set(fromHeader, ZrodloJezyka.Naglowek);
            }
            else if (user is { } userId)
            {
                var preferences = sp.GetRequiredService<ILanguagePreferences>();
                var own = catalog.Resolve(await preferences.GetUserLanguageAsync(userId, ct).ConfigureAwait(false));
                var firm = tenant is { } t ? catalog.Resolve(await preferences.GetFirmLanguageAsync(t, ct).ConfigureAwait(false)) : null;
                if (own is not null)
                {
                    current.Set(own, ZrodloJezyka.Uzytkownik, firm is null ? null : [firm]);
                }
                else if (firm is not null)
                {
                    current.Set(firm, ZrodloJezyka.Firma);
                }
            }

            if (tenant is { } tenantId && user is not null)
            {
                await sp.GetRequiredService<ITenantTranslationOverrides>().EnsureLoadedAsync(tenantId, ct).ConfigureAwait(false);
            }

            CultureInfo.CurrentUICulture = current.Culture;
            context.Response.Headers.ContentLanguage = current.Code;
            context.Response.Headers.Append("Vary", "Accept-Language");
            await next(context).ConfigureAwait(false);
        });
        return app;
    }
}
