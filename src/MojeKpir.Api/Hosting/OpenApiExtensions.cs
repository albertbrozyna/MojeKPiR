using Scalar.AspNetCore;

namespace MojeKpir.Api.Hosting;

/// <summary>Dokument OpenAPI i UI Scalar — wyłącznie poza produkcją i po jawnym włączeniu.</summary>
internal static class OpenApiExtensions
{
    public const string DocumentName = "v1";

    public static IServiceCollection AddOpenApiDefaults(this IServiceCollection services)
    {
        services.AddOpenApi(DocumentName);
        return services;
    }

    public static WebApplication MapOpenApiDefaults(this WebApplication app)
    {
        if (app.Environment.IsProduction() || !app.Configuration.GetValue<bool>("OpenApi:Enabled"))
        {
            return app;
        }

        app.MapOpenApi();
        app.MapScalarApiReference().WithSecurityHeadersPolicy(SecurityExtensions.ApiReferencePolicy);

        return app;
    }
}
