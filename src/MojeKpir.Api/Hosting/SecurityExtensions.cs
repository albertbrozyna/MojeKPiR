using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace MojeKpir.Api.Hosting;

/// <summary>HTTPS, HSTS, nagłówki przekazywane przez proxy i nagłówki bezpieczeństwa odpowiedzi.</summary>
internal static class SecurityExtensions
{
    /// <summary>Polityka nagłówków dla UI dokumentacji API (Scalar) — tylko poza produkcją.</summary>
    public const string ApiReferencePolicy = "api-reference";

    public static IServiceCollection AddSecurityDefaults(this IServiceCollection services, IConfiguration configuration)
    {
        var forwarded = configuration.GetSection("ForwardedHeaders").Get<ForwardedHeadersSettings>() ?? new ForwardedHeadersSettings();

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

            // Domyślnie nie ufamy żadnemu proxy; zaufane adresy wyłącznie z konfiguracji.
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();

            foreach (var proxy in forwarded.KnownProxies)
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            }

            foreach (var network in forwarded.KnownNetworks)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });

        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
            options.IncludeSubDomains = true;
        });

        services.AddSecurityHeaderPolicies(builder => builder
            .SetDefaultPolicy(policy => AddCommonHeaders(policy)
                .AddContentSecurityPolicy(csp =>
                {
                    csp.AddDefaultSrc().None();
                    csp.AddFrameAncestors().None();
                }))
            .AddPolicy(ApiReferencePolicy, policy => AddCommonHeaders(policy)));

        return services;
    }

    public static WebApplication UseSecurityDefaults(this WebApplication app)
    {
        app.UseForwardedHeaders();

        // Lokalny stack (docker compose, test e2e) działa po zwykłym HTTP na pętli zwrotnej, a ciasteczka `__Host-*` i antiforgery
        // wymagają HTTPS (bez tego /bff/csrf zwracał 500). Flaga działa wyłącznie poza Production; za TLS-proxy używa się X-Forwarded-Proto.
        if (app.Configuration.GetValue<bool>("Security:TreatRequestsAsHttps") && !app.Environment.IsProduction())
        {
            app.Use((context, next) =>
            {
                context.Request.Scheme = Uri.UriSchemeHttps;
                return next(context);
            });
        }

        app.UseSecurityHeaders();

        // Odpowiedzi API i sesji zawierają dane firmy, więc przeglądarka i proxy ich nie zapisują. Endpoint może ustawić własną zasadę.
        app.Use((context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/bff"))
            {
                context.Response.OnStarting(() =>
                {
                    if (string.IsNullOrEmpty(context.Response.Headers.CacheControl))
                    {
                        context.Response.Headers.CacheControl = "no-store";
                    }

                    return Task.CompletedTask;
                });
            }

            return next(context);
        });

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
            app.UseHttpsRedirection();
        }

        return app;
    }

    private static HeaderPolicyCollection AddCommonHeaders(HeaderPolicyCollection policy) => policy
        .AddContentTypeOptionsNoSniff()
        .AddReferrerPolicyNoReferrer()
        .AddFrameOptionsDeny()
        .AddPermissionsPolicyWithDefaultSecureDirectives()
        .AddCrossOriginOpenerPolicy(builder => builder.SameOrigin())
        .AddCrossOriginResourcePolicy(builder => builder.SameOrigin())
        .RemoveServerHeader();

    private sealed class ForwardedHeadersSettings
    {
        public string[] KnownProxies { get; init; } = [];

        public string[] KnownNetworks { get; init; } = [];
    }
}
