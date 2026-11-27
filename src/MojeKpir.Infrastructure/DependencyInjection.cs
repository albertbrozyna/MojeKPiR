using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Infrastructure.Messaging;
using MojeKpir.Infrastructure.Messaging.Outbox;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.Persistence.Interceptors;

namespace MojeKpir.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, ModuleCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(catalog);

        var connectionString = configuration.GetConnectionString("App")
            ?? throw new InvalidOperationException("Brak ConnectionStrings:App (rola mojekpir_app).");

        var assemblies = catalog.Assemblies.Append(typeof(DependencyInjection).Assembly).Distinct().ToList();
        services.AddSingleton(new ModelAssemblies(assemblies));
        services.AddSingleton(new EventContractRegistry(Domain.AssemblyReference.Assembly.AsEnumerable().Concat(assemblies)));
        services.AddSingleton<EventSerializer>();
        services.AddSingleton<DomainEventsToOutboxInterceptor>();

        services.AddDbContext<AppDbContext>((sp, options) => options
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<DomainEventsToOutboxInterceptor>()));

        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.Configure<OutboxOptions>(configuration.GetSection(OutboxOptions.Section));
        services.AddSingleton<OutboxRunner>();
        services.AddHostedService<OutboxProcessor>();
        return services;
    }

    private static IEnumerable<Assembly> AsEnumerable(this Assembly assembly)
    {
        yield return assembly;
    }
}
