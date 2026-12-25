using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Formatting.Compact;

namespace MojeKpir.Api.Hosting;

/// <summary>Logi strukturalne (Serilog) i telemetria (OpenTelemetry: ślady, metryki, logi).</summary>
internal static class ObservabilityExtensions
{
    public const string ServiceName = "MojeKpir.Api";
    public const string MeterName = "MojeKpir";
    private const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        var otlpEnabled = !string.IsNullOrWhiteSpace(builder.Configuration[OtlpEndpointKey]);
        var configuration = builder.Configuration;

        builder.Services.AddSerilog((services, logger) =>
        {
            logger
                .ReadFrom.Configuration(configuration)
                .ReadFrom.Services(services)
                .Destructure.With(new SensitiveDestructuringPolicy())
                .Enrich.FromLogContext()
                .Enrich.With(new MaskowanieSciezek())
                .WriteTo.Console(new RenderedCompactJsonFormatter());

            if (otlpEnabled)
            {
                // Endpoint, protokół i nagłówki sink czyta ze standardowych zmiennych OTEL_EXPORTER_OTLP_*.
                logger.WriteTo.OpenTelemetry();
            }
        },
        preserveStaticLogger: true); // statyczny Log.Logger nie jest nadpisywany — hosty (też równoległe w testach) mają własne loggery

        var openTelemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(o =>
                {
                    o.EnrichWithHttpRequest = (slad, _) => MaskowanieSciezek.Maskuj(slad);
                    o.EnrichWithHttpResponse = (slad, _) => MaskowanieSciezek.Maskuj(slad);
                })
                .AddHttpClientInstrumentation(o => o.FilterHttpRequestMessage = z => !MojeKpir.Infrastructure.Kontrahenci.Weryfikacje.OdpornoscUslugi.BezSladu(z)))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(MeterName));

        if (otlpEnabled)
        {
            openTelemetry.UseOtlpExporter();
        }

        return builder;
    }

    public static WebApplication UseObservability(this WebApplication app)
    {
        app.UseSerilogRequestLogging();
        return app;
    }
}
