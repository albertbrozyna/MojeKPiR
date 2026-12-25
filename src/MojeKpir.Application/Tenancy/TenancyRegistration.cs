using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Behaviors;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Application.Tenancy;

public static class TenancyServiceCollectionExtensions
{
    /// <summary>Rdzeń tenancy: katalog uprawnień z providerów wszystkich assembly, szablony ról i behaviors.</summary>
    public static IServiceCollection AddTenancyApplication(this IServiceCollection services, IConfiguration configuration, ModuleCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(catalog);

        services.Configure<TenancyOptions>(configuration.GetSection(TenancyOptions.Section));
        var assemblies = catalog.Assemblies.Append(typeof(TenancyServiceCollectionExtensions).Assembly).Distinct().ToList();
        foreach (var type in assemblies.SelectMany(a => a.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IPermissionProvider).IsAssignableFrom(t)))
        {
            services.AddSingleton(typeof(IPermissionProvider), type);
        }

        foreach (var type in assemblies.SelectMany(a => a.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IRoleTemplate).IsAssignableFrom(t)))
        {
            services.AddSingleton(typeof(IRoleTemplate), type);
        }

        services.Configure<Reguly.RuleOptions>(configuration.GetSection(Reguly.RuleOptions.Section));
        foreach (var type in assemblies.SelectMany(a => a.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(Reguly.IRuleDefinitionProvider).IsAssignableFrom(t)))
        {
            services.AddSingleton(typeof(Reguly.IRuleDefinitionProvider), type);
        }

        services.AddSingleton<Reguly.RuleDefinitionCatalog>();
        services.AddScoped<Reguly.IRuleSetResolver, Reguly.RuleSetResolver>();
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(Reguly.QueryCachingBehavior<,>));
        services.AddSingleton<PermissionCatalog>();
        foreach (var type in assemblies.SelectMany(a => a.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(Navigation.INavigationProvider).IsAssignableFrom(t)))
        {
            services.AddSingleton(typeof(Navigation.INavigationProvider), type);
        }

        services.AddSingleton<Navigation.NavigationCatalog>();
        services.AddSingleton<Jobs.SystemRoleSynchronizer>();
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>));
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(TenantContextBehavior<,>));
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(Idempotency.IdempotencyBehavior<,>));
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(ApiKeyAccessBehavior<,>));
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(MfaEnforcementBehavior<,>));
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(Security.StepUp.StepUpBehavior<,>));
        services.Configure<Security.StepUp.SecurityOptions>(configuration.GetSection(Security.StepUp.SecurityOptions.Section));
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(Security.AuditBehavior<,>));
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(Security.AuditFailureBehavior<,>));
        services.AddSingleton<Security.IZdarzeniaBezpieczenstwa, Security.ZdarzeniaBezpieczenstwa>();
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(Security.ZdarzeniaBezpieczenstwaBehavior<,>));
        services.Configure<Security.Jobs.PrzeszyfrowanieOptions>(configuration.GetSection(Security.Jobs.PrzeszyfrowanieOptions.Section));
        services.AddScoped<Security.Jobs.ReencryptionRunner>();
        return services;
    }
}
