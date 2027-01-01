using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Zalaczniki.Hosts;

namespace MojeKpir.Application.Zalaczniki;

public static class ZalacznikiDependencyInjection
{
    /// <summary>Rejestracja modułu załączników (wywoływana z <c>AddApplication</c>); handlery i walidatory dochodzą ze skanowania assembly.</summary>
    internal static IServiceCollection AddZalacznikiApplication(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<ZalacznikiOptions>(configuration.GetSection(ZalacznikiOptions.Section));
        services.TryAddSingleton<IContentTypeDetector, MagicBytesDetector>();
        services.TryAddScoped<ZalacznikiContent>();
        services.AddScoped<WlascicieleZalacznikow>();
        services.AddSingleton<SprzatanieMagazynu>();
        services.TryAddSingleton<RetencjaZalacznikow>();
        services.AddSingleton<RetencjaZalacznikowRaport>();
        services.AddScoped<PowiadomieniaRetencji>();

        // Pierwszy adopter: kontrahent (nowy właściciel = nowe klasy IWlascicielZalacznika + IActionProvider + IActionResourceExtension).
        services.AddScoped<IWlascicielZalacznika, KontrahentWlascicielZalacznikow>();
        // IActionProvider<>, walidatory, handlery i IPermissionProvider dochodzą ze skanowania assembly (AddApplication / TenancyRegistration).
        services.AddScoped<IActionResourceExtension, KontrahentZalacznikiActionExtension>();
        return services;
    }
}
