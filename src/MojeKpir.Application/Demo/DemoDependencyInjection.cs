using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scrutor;

namespace MojeKpir.Application.Demo;

public static class DemoDependencyInjection
{
    /// <summary>Rejestruje tryb demo i skanuje assembly modułów/pluginów w poszukiwaniu <see cref="IDemoDataContributor"/> (nowy dostawca = nowy plik).</summary>
    public static IServiceCollection AddDemoApplication(this IServiceCollection services, IConfiguration configuration, IEnumerable<System.Reflection.Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Configure<DemoOptions>(configuration.GetSection(DemoOptions.Section));
        services.Scan(scan => scan
            .FromAssemblies(assemblies)
            .AddClasses(c => c.AssignableTo<IDemoDataContributor>(), publicOnly: false)
            .UsingRegistrationStrategy(RegistrationStrategy.Append)
            .As<IDemoDataContributor>()
            .WithScopedLifetime());
        services.AddScoped<DemoSeeder>();
        return services;
    }
}
