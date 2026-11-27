using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Infrastructure.Persistence;
using AspNetIdentityOptions = Microsoft.AspNetCore.Identity.IdentityOptions;

namespace MojeKpir.Infrastructure.Identity;

/// <summary>Rejestracja adapterów tożsamości (rdzeń, zawsze włączony): Identity Core, JWT (ES256), SMTP, HIBP, Data Protection w bazie.</summary>
public static class IdentityInfrastructureExtensions
{
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<IdentityInfrastructureOptions>(configuration.GetSection("Identity"));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.Section));
        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.Section));
        services.Configure<BreachCheckOptions>(configuration.GetSection(BreachCheckOptions.Section));

        services.AddMemoryCache();
        services.AddSingleton<DbDataProtectionRepository>();
        services.AddDataProtection().SetApplicationName("MojeKPiR");
        services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(sp =>
            new ConfigureOptions<KeyManagementOptions>(o => o.XmlRepository = sp.GetRequiredService<DbDataProtectionRepository>()));

        services.AddOptions<DataProtectionTokenProviderOptions>().Configure<IOptions<IdentityInfrastructureOptions>>(
            (o, infra) => o.TokenLifespan = infra.Value.EmailTokenLifetime);
        services.AddOptions<PasswordResetTokenProviderOptions>().Configure<IOptions<IdentityInfrastructureOptions>>(
            (o, infra) => o.TokenLifespan = infra.Value.PasswordResetTokenLifetime);
        services.AddOptions<PasswordHasherOptions>().Configure<IOptions<IdentityInfrastructureOptions>>(
            (o, infra) => o.IterationCount = infra.Value.PasswordHashIterations);

        services.AddIdentityCore<AppUser>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.ProviderName);
        services.AddOptions<AspNetIdentityOptions>().Configure<IOptions<IdentityInfrastructureOptions>>((o, infra) =>
        {
            var settings = infra.Value;
            o.User.RequireUniqueEmail = true;
            o.Password.RequiredLength = settings.MinPasswordLength;
            o.Password.RequireDigit = false;
            o.Password.RequireLowercase = false;
            o.Password.RequireUppercase = false;
            o.Password.RequireNonAlphanumeric = false;
            o.Password.RequiredUniqueChars = 1;
            o.Lockout.AllowedForNewUsers = true;
            o.Lockout.MaxFailedAccessAttempts = settings.MaxFailedAccessAttempts;
            o.Lockout.DefaultLockoutTimeSpan = settings.LockoutDuration;
            o.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.ProviderName;
            o.Tokens.ChangeEmailTokenProvider = TokenOptions.DefaultProvider;
        });

        services.AddSingleton<JwtKeyProvider>();
        services.AddScoped<ITokenIssuer, JwtTokenIssuer>();
        services.AddScoped<IIdentityGateway, IdentityGateway>();
        services.AddScoped<ISesjaRepository, SesjaRepository>();
        services.AddScoped<ICookieSessionAuthenticator, CookieSessionAuthenticator>();
        services.AddScoped<ISessionStatus, SessionStatus>();
        services.AddScoped<IEventPublisher, OutboxEventPublisher>();
        services.AddSingleton<IBusinessCalendar, BusinessCalendar>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddHttpClient<IBreachedPasswordChecker, HibpBreachedPasswordChecker>((sp, client) =>
            client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<BreachCheckOptions>>().Value.BaseUrl));

        return services;
    }
}
