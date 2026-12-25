using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Tenancy.Abstractions;

namespace MojeKpir.Infrastructure.Tenancy;

public static class TenancyInfrastructureExtensions
{
    /// <summary>Kontekst tenanta, repozytoria, interceptory (połączenie + zapis) i cache uprawnień — rdzeń, zawsze włączony.</summary>
    public static IServiceCollection AddTenancyInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<TenancyInfrastructureOptions>(configuration.GetSection("Tenancy"));
        services.AddSingleton<PermissionCache>();
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<TenantConnectionInterceptor>();
        services.AddScoped<TenantSaveChangesInterceptor>();
        services.AddScoped<ICurrentPermissions, CurrentPermissions>();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<ICzlonkostwoRepository, CzlonkostwoRepository>();
        services.AddScoped<IRolaRepository, RolaRepository>();
        services.AddScoped<IZaproszenieRepository, ZaproszenieRepository>();
        services.AddScoped<IKluczApiRepository, KluczApiRepository>();
        services.AddScoped<IApiKeyAuthenticator, ApiKeyAuthenticator>();
        services.AddScoped<MojeKpir.Application.Identity.Mfa.IMfaRepository, MojeKpir.Infrastructure.Identity.Mfa.MfaRepository>();
        services.AddSingleton<MojeKpir.Application.Identity.Mfa.ITotp, MojeKpir.Infrastructure.Identity.Mfa.TotpService>();
        services.AddSingleton<MojeKpir.Application.Identity.Mfa.IMfaChallengeTokens, MojeKpir.Infrastructure.Identity.Mfa.MfaChallengeTokens>();
        services.AddScoped<MojeKpir.Application.Identity.Mfa.IPrivilegedRoleChecker, MojeKpir.Infrastructure.Identity.Mfa.PrivilegedRoleChecker>();
        services.AddSingleton<MojeKpir.Application.Security.IReencryptable, MojeKpir.Infrastructure.Identity.Mfa.MfaSecretReencryptor>();
        services.AddScoped<MojeKpir.Application.Tenancy.Idempotency.IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<MojeKpir.Application.Admin.IOutboxAdmin, MojeKpir.Infrastructure.Messaging.Outbox.OutboxAdmin>();
        services.Configure<MojeKpir.Infrastructure.Security.KeyOptions>(configuration.GetSection(MojeKpir.Infrastructure.Security.KeyOptions.Section));
        services.AddSingleton<MojeKpir.Application.Security.IKeyProvider, MojeKpir.Infrastructure.Security.LocalKeyProvider>();
        services.AddSingleton<MojeKpir.Application.Security.IInstanceKeyRevocation, MojeKpir.Infrastructure.Security.InstanceKeyRevocation>();
        services.AddSingleton<MojeKpir.Infrastructure.Security.EnvelopeEncryptionService>();
        services.AddSingleton<MojeKpir.Application.Security.IFieldEncryptor>(sp => sp.GetRequiredService<MojeKpir.Infrastructure.Security.EnvelopeEncryptionService>());
        services.AddSingleton<MojeKpir.Application.Security.IBlindIndexer>(sp => sp.GetRequiredService<MojeKpir.Infrastructure.Security.EnvelopeEncryptionService>());
        services.AddSingleton<MojeKpir.Application.Security.IDekRotation>(sp => sp.GetRequiredService<MojeKpir.Infrastructure.Security.EnvelopeEncryptionService>());
        services.AddScoped<MojeKpir.Application.Security.IAuditLog, MojeKpir.Infrastructure.Security.AuditLogWriter>();
        services.AddScoped<MojeKpir.Application.Security.IAuditChangeCollector, MojeKpir.Infrastructure.Security.AuditChangeCollector>();
        services.AddScoped<MojeKpir.Application.Reguly.IRuleStore, MojeKpir.Infrastructure.Reguly.RuleStore>();
        services.AddSingleton<MojeKpir.Application.Reguly.IRuleValueSerializer, MojeKpir.Infrastructure.Reguly.RuleValueSerializer>();
        services.AddSingleton<MojeKpir.Application.Reguly.IQueryCache, MojeKpir.Infrastructure.Reguly.MemoryQueryCache>();
        services.AddHostedService<SystemRoleSyncHostedService>();
        return services;
    }
}
