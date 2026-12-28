using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.FeatureManagement;

namespace MojeKpir.Api.Hosting;

/// <summary>Składa domyślną konfigurację hosta API z poszczególnych rozszerzeń.</summary>
internal static class ApiDefaultsExtensions
{
    /// <summary>Globalny limit treści żądania; upload dokumentów ma własny limit (etap 05d).</summary>
    public const long MaxRequestBodySizeBytes = 1024 * 1024;

    public static IServiceCollection AddApiDefaults(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<KestrelServerOptions>(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = MaxRequestBodySizeBytes;
        });

        services.AddSecurityDefaults(configuration);
        services.AddApiCompression(configuration);
        services.AddProblemDetailsDefaults();
        services.AddOpenApiDefaults();
        services.AddJsonDefaults();
        services.AddFeatureManagement();
        services.AddHealthChecks();

        return services;
    }

    public static WebApplication UseApiDefaults(this WebApplication app)
    {
        app.UseSecurityDefaults();
        app.UseApiCompression();
        app.UseProblemDetailsDefaults();
        app.UseObservability();
        app.MapOpenApiDefaults();

        return app;
    }
}
