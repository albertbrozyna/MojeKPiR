using System.Diagnostics;

namespace MojeKpir.Api.Hosting;

/// <summary>Odpowiedzi błędów w formacie RFC 9457 bez ujawniania szczegółów wyjątków.</summary>
internal static class ProblemDetailsExtensions
{
    public static IServiceCollection AddProblemDetailsDefaults(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;

            // Treść wyjątku nigdy nie trafia do klienta (Information Disclosure, THREAT-MODEL).
            context.ProblemDetails.Extensions.Remove("exception");
            if (context.Exception is not null)
            {
                context.ProblemDetails.Detail = null;
            }
        });

        services.AddExceptionHandler<InvalidTextExceptionHandler>();
        return services;
    }

    public static WebApplication UseProblemDetailsDefaults(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        return app;
    }
}
