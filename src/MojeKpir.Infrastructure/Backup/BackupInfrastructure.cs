using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Rodo;

namespace MojeKpir.Infrastructure.Backup;

public static class BackupInfrastructureExtensions
{
    public static IServiceCollection AddBackupInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IBackupDatabase, BackupDatabase>();
        services.AddSingleton<IBackupSink, LocalBackupSink>();
        services.AddScoped<IBackupCipher, BackupCipher>();
        services.AddScoped<IBackupStore, BackupStore>();
        services.AddSingleton<IAuditArchiveVerifier, AuditArchiveVerifier>();
        services.AddSingleton<IBackupJson, BackupJson>();
        services.AddScoped<ITenantLifecycleStore, TenantLifecycleStore>();
        services.AddScoped<IRodoStore, RodoStore>();
        return services;
    }
}
