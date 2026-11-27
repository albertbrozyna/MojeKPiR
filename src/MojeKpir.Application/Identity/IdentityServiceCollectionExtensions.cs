using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Emails;
using MojeKpir.Application.Identity.Sessions;

namespace MojeKpir.Application.Identity;

/// <summary>Rdzeń tożsamości (zawsze włączony, niezależnie od <c>Modules:Enabled</c>).</summary>
public static class IdentityServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityApplication(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<IdentityOptions>(configuration.GetSection(IdentityOptions.Section));
        services.AddScoped<SessionIssuer>();
        services.AddSingleton<EmailTemplateRegistry>();
        foreach (var type in typeof(IdentityServiceCollectionExtensions).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IEmailTemplate).IsAssignableFrom(t)))
        {
            services.AddSingleton(typeof(IEmailTemplate), type);
        }

        return services;
    }
}
