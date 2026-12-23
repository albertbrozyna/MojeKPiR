using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Scrutor;

namespace MojeKpir.Application.Jpk;

public static class JpkDependencyInjection
{
    /// <summary>Rejestry JPK: generatory (<see cref="IJpkGenerator"/>) i blokady okresów (<see cref="IJpkBlokadaOkresu"/>) ze skanu assembly rdzenia i pluginów — nowa rodzina JPK to nowa klasa.</summary>
    public static IServiceCollection AddJpkApplication(this IServiceCollection services, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Scan(scan => scan
            .FromAssemblies(assemblies)
            .AddClasses(c => c.AssignableToAny(typeof(IJpkGenerator), typeof(IJpkBlokadaOkresu)), publicOnly: false)
            .UsingRegistrationStrategy(RegistrationStrategy.Append)
            .AsImplementedInterfaces()
            .WithScopedLifetime());
        services.AddScoped<ArchiwizowanieJpk>();
        services.AddScoped<DanePodatnikaJpk>();
        return services;
    }
}
