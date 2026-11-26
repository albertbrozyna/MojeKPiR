using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MojeKpir.Api.Hosting;

/// <summary>Sondy zdrowia: <c>/health/live</c> (proces) i <c>/health/ready</c> (zależności z tagiem <c>ready</c>).</summary>
internal static class HealthEndpoints
{
    public const string ReadyTag = "ready";
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";

    public static WebApplication MapHealthEndpoints(this WebApplication app)
    {
        app.MapHealthChecks(LivePath, new HealthCheckOptions
        {
            Predicate = _ => false,
        });

        var readyOptions = new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(ReadyTag),
        };

        // Szczegóły checków tylko w Development (Information Disclosure, THREAT-MODEL).
        if (app.Environment.IsDevelopment())
        {
            readyOptions.ResponseWriter = WriteDetailedAsync;
        }

        app.MapHealthChecks(ReadyPath, readyOptions);

        return app;
    }

    private static Task WriteDetailedAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        var payload = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(
                entry => entry.Key,
                entry => new { status = entry.Value.Status.ToString(), durationMs = entry.Value.Duration.TotalMilliseconds }),
        };
        return JsonSerializer.SerializeAsync(context.Response.Body, payload, cancellationToken: context.RequestAborted);
    }
}
