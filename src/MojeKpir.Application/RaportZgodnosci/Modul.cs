using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Application.RaportZgodnosci;

public static class RaportZgodnosciDependencyInjection
{
    /// <summary>
    /// Rejestracja raportu zgodności (z <c>AddApplication</c>): sekcje (<see cref="IComplianceSection"/>) ze skanu wszystkich assembly (rdzeń i pluginy) —
    /// nowa sekcja = nowa klasa, bez edycji istniejących plików (ADR-108).
    /// </summary>
    internal static IServiceCollection AddRaportZgodnosciApplication(this IServiceCollection services, IConfiguration configuration, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Configure<RaportZgodnosciOptions>(configuration.GetSection(RaportZgodnosciOptions.Section));
        services.Scan(scan => scan
            .FromAssemblies(assemblies.Append(typeof(RaportZgodnosciDependencyInjection).Assembly).Distinct())
            .AddClasses(c => c.AssignableTo<IComplianceSection>(), publicOnly: false)
            .As<IComplianceSection>()
            .WithScopedLifetime());
        services.AddScoped<RejestrSekcjiZgodnosci>();
        services.AddScoped<IComplianceReportRunner, RaportyDoPakietu>();
        services.AddScoped<GeneratorPakietuZgodnosci>();
        services.AddSingleton<RaportZgodnosciJobRunner>();
        return services;
    }
}

internal sealed class RaportZgodnosciPermissionProvider : IPermissionProvider
{
    public string Modul => "RaportZgodnosci";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("raport-zgodnosci", "przegladaj", "Lista, stan i weryfikacja pakietów raportu zgodności dla kontroli", PermissionTags.DlaAudytora),
        new("raport-zgodnosci", "generuj", "Generowanie i pobieranie pakietu raportu zgodności dla kontroli (ZIP z manifestem i podpisem)", PermissionTags.DlaAudytora),
    ];
}
