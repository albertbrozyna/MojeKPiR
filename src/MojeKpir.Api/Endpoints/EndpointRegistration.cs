using System.Reflection;
using Asp.Versioning;
using Asp.Versioning.Builder;
using MojeKpir.Application.Abstractions.Modules;

namespace MojeKpir.Api.Endpoints;

internal static class EndpointRegistration
{
    public static IServiceCollection AddEndpointsFrom(this IServiceCollection services, IEnumerable<Assembly> assemblies)
    {
        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(1, 0);
            options.AssumeDefaultVersionWhenUnspecified = false;
            options.ReportApiVersions = true;
        });

        foreach (var type in assemblies.Distinct().SelectMany(a => a.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IEndpoint).IsAssignableFrom(t)))
        {
            services.AddTransient(typeof(IEndpoint), type);
        }

        return services;
    }

    public static WebApplication MapRegisteredEndpoints(this WebApplication app)
    {
        ApiVersionSet versionSet = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1, 0)).ReportApiVersions().Build();
        var group = app.MapGroup("/api/v{version:apiVersion}").WithApiVersionSet(versionSet);

        foreach (var endpoint in app.Services.GetServices<IEndpoint>())
        {
            endpoint.MapEndpoint(group);
        }

        return app;
    }

    public static ModuleCatalog GetModuleCatalog(this WebApplication app) => app.Services.GetRequiredService<ModuleCatalog>();
}
