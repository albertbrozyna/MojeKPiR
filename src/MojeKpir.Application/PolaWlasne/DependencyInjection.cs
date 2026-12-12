using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scrutor;

namespace MojeKpir.Application.PolaWlasne;

public static class PolaWlasneDependencyInjection
{
    /// <summary>
    /// Rejestruje rejestr pól własnych i serwis oraz skanuje assembly modułów/pluginów w poszukiwaniu <see cref="IFieldType"/>,
    /// <see cref="ICustomFieldsHost"/> i <see cref="ICustomFieldReferenceTarget"/> — nowy typ pola/encja = nowa klasa, bez edycji rdzenia.
    /// </summary>
    public static IServiceCollection AddPolaWlasneApplication(this IServiceCollection services, IEnumerable<System.Reflection.Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Scan(scan => scan
            .FromAssemblies(assemblies)
            .AddClasses(c => c.AssignableToAny(typeof(IFieldType), typeof(ICustomFieldsHost), typeof(ICustomFieldReferenceTarget)), publicOnly: false)
            .UsingRegistrationStrategy(RegistrationStrategy.Append)
            .As(t => t.GetInterfaces().Where(i => i == typeof(IFieldType) || i == typeof(ICustomFieldsHost) || i == typeof(ICustomFieldReferenceTarget)))
            .WithScopedLifetime());
        services.TryAddScoped<CustomFieldRegistry>();
        services.TryAddScoped<IReferenceResolver>(sp => sp.GetRequiredService<CustomFieldRegistry>());
        services.TryAddScoped<ICustomFieldsService, CustomFieldsService>();
        return services;
    }
}
