using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Application.ZdrowieKsiegi;

public static class ZdrowieKsiegiDependencyInjection
{
    /// <summary>„Zdrowie księgi” (etap 20, ADR-109): kontrole <see cref="IKontrolaSpojnosci"/> ze skanu rdzenia i pluginów.</summary>
    internal static IServiceCollection AddZdrowieKsiegiApplication(this IServiceCollection services, IConfiguration configuration, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Configure<ZdrowieKsiegiOptions>(configuration.GetSection(ZdrowieKsiegiOptions.Section));
        services.Scan(scan => scan
            .FromAssemblies(assemblies.Append(typeof(ZdrowieKsiegiDependencyInjection).Assembly).Distinct())
            .AddClasses(c => c.AssignableTo<IKontrolaSpojnosci>(), publicOnly: false)
            .As<IKontrolaSpojnosci>()
            .WithScopedLifetime());
        services.AddScoped<RejestrKontroli>();
        services.AddScoped<SprawdzanieKsiag>();
        services.AddScoped<PowiadomieniaZdrowia>();
        services.AddSingleton<ZdrowieKsiegiJobRunner>();
        return services;
    }
}

internal sealed class ZdrowieKsiegiPermissionProvider : IPermissionProvider
{
    public string Modul => "ZdrowieKsiegi";

    public IEnumerable<PermissionDefinition> Permissions => [new("zdrowie-ksiegi", "odczyt", "Kontrole spójności ksiąg (bez uprawnienia modułu jego kontrole są pomijane)", PermissionTags.DlaAudytora)];
}

internal sealed class ZdrowieKsiegiNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items => [new("zdrowie-ksiegi", "Zdrowie księgi", "/zdrowie-ksiegi", "monitor_heart", SprawdzanieKsiag.Uprawnienie, 40, "Raporty")];
}
