using System.Diagnostics;
using MojeKpir.Application.Tlumaczenia;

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

            // Problemy bez własnego kodu (401/404/405/500 z frameworka) dostają tytuł w języku żądania (klucz error.http.{status}); ADR-064.
            if (!context.ProblemDetails.Extensions.ContainsKey("code")
                && context.HttpContext.RequestServices.GetService<ITranslator>() is { } translator
                && context.ProblemDetails.Status is { } status
                && translator.Has($"error.http.{status}"))
            {
                context.ProblemDetails.Title = translator.T($"error.http.{status}");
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
