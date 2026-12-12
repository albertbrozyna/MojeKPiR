using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Rodo;

namespace MojeKpir.Application.Backup;

public static class BackupDependencyInjection
{
    /// <summary>
    /// Rejestracja kopii zapasowych i RODO (wywoływana z <c>AddApplication</c>). Moduł dokłada tabele do archiwum klasą <see cref="IBackupContributor"/>
    /// (skanowaną ze wszystkich włączonych assembly, także pluginów) — bez edycji istniejących plików.
    /// </summary>
    internal static IServiceCollection AddBackupApplication(this IServiceCollection services, IConfiguration configuration, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);

        services.Configure<BackupOptions>(configuration.GetSection(BackupOptions.Section));
        services.Configure<RodoOptions>(configuration.GetSection(RodoOptions.Section));
        services.AddSingleton<IValidateOptions<BackupOptions>, BackupOptionsValidator>();

        services.Scan(scan => scan
            .FromAssemblies(assemblies.Append(typeof(BackupDependencyInjection).Assembly).Distinct())
            .AddClasses(c => c.AssignableTo<IBackupContributor>(), publicOnly: false)
            .As<IBackupContributor>()
            .WithScopedLifetime());

        services.AddScoped<BackupModules>();
        services.AddScoped<BackupExporter>();
        services.AddScoped<BackupImporter>();
        services.AddScoped<BackupProcessor>();
        services.AddSingleton<BackupJobRunner>();
        services.AddSingleton<RetencjaRunner>();
        return services;
    }
}
