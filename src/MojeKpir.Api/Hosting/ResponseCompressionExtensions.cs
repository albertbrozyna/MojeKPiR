using Microsoft.AspNetCore.ResponseCompression;

namespace MojeKpir.Api.Hosting;

/// <summary>
/// Kompresja odpowiedzi (Brotli, Gzip). Ze względu na atak BREACH nie jest włączana dla HTTPS
/// bez jawnej zgody (<c>Compression:EnableForHttps</c>); za reverse proxy z TLS Kestrel widzi HTTP.
/// Kompresowane są tylko typy JSON/tekst, nie pliki binarne ani PDF.
/// </summary>
internal static class ResponseCompressionExtensions
{
    public const string SectionName = "Compression";

    public static IServiceCollection AddApiCompression(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        if (!section.GetValue("Enabled", true))
        {
            return services;
        }

        var enableForHttps = section.GetValue("EnableForHttps", false);
        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = enableForHttps;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
            options.MimeTypes = ["application/json", "application/problem+json", "text/plain", "text/csv", "application/xml"];
        });

        return services;
    }

    public static WebApplication UseApiCompression(this WebApplication app)
    {
        if (app.Configuration.GetSection(SectionName).GetValue("Enabled", true))
        {
            app.UseResponseCompression();
        }

        return app;
    }
}
