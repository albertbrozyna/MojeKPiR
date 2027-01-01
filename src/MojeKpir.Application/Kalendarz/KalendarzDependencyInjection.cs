using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Domain.Kalendarz;
using Scrutor;

namespace MojeKpir.Application.Kalendarz;

public static class KalendarzDependencyInjection
{
    /// <summary>Rejestry źródeł terminów, kanałów powiadomień i dni wolnych: skan assembly rdzenia i pluginów (nowy element = nowa klasa, bez edycji rejestru).</summary>
    internal static IServiceCollection AddKalendarzApplication(this IServiceCollection services, IConfiguration configuration, IEnumerable<System.Reflection.Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Configure<KalendarzOptions>(configuration.GetSection(KalendarzOptions.Section));
        services.Scan(scan => scan
            .FromAssemblies(assemblies)
            .AddClasses(c => c.AssignableToAny(typeof(IDeadlineSource), typeof(INotificationChannel), typeof(IDniWolneZrodlo)), publicOnly: false)
            .UsingRegistrationStrategy(RegistrationStrategy.Append)
            .As(t => t.GetInterfaces().Where(i => i == typeof(IDeadlineSource) || i == typeof(INotificationChannel) || i == typeof(IDniWolneZrodlo)))
            .WithScopedLifetime());
        services.TryAddScoped<DniWolneKatalog>();
        services.TryAddScoped<KalendarzZbieracz>();
        services.TryAddScoped<INotificationService, NotificationService>();
        services.TryAddScoped<OdbiorcyPowiadomien>();
        services.TryAddScoped<PrzypomnieniaFirmyRunner>();
        services.TryAddScoped<ZestawieniaFirmyRunner>();
        services.TryAddScoped<KalendarzJobRunner>();
        return services;
    }
}
