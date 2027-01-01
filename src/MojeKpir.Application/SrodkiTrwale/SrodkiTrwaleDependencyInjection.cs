using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MojeKpir.Application.SrodkiTrwale;

public static class SrodkiTrwaleDependencyInjection
{
    /// <summary>Serwisy ewidencji środków trwałych: wspólny zapis kosztów (ADR-111) i automat odpisów. Część rdzenia, więc lista <c>Modules:Enabled</c> ich nie wyłącza.</summary>
    internal static IServiceCollection AddSrodkiTrwaleApplication(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<AmortyzacjaAutomatOptions>(configuration.GetSection(AmortyzacjaAutomatOptions.Section));
        services.AddScoped<ZapisKosztowSrodkow>();
        services.AddScoped<NaliczanieAutomatyczne>();
        services.AddSingleton<AmortyzacjaAutomatRunner>();
        return services;
    }
}
