using System.Globalization;
using System.Reflection;
using FluentValidation;
using FluentValidation.Resources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MojeKpir.Application.Tlumaczenia;

public static class TlumaczeniaDependencyInjection
{
    /// <summary>Rejestruje tłumaczenia (ADR-064): katalog z zasobów <c>i18n.*.json</c> rdzenia i pluginów, tłumacz, język żądania, reguły liczby mnogiej.</summary>
    public static IServiceCollection AddTlumaczeniaApplication(this IServiceCollection services, IConfiguration configuration, IReadOnlyList<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);

        services.Configure<TlumaczeniaOptions>(configuration.GetSection(TlumaczeniaOptions.Section));
        var options = configuration.GetSection(TlumaczeniaOptions.Section).Get<TlumaczeniaOptions>() ?? new TlumaczeniaOptions();
        var catalog = TranslationCatalog.Load(assemblies, options.JezykDomyslny);
        services.AddSingleton(catalog);

        // Reguły liczby mnogiej: wbudowane + z assembly pluginów (nowy język = nowa klasa IPluralRule).
        var ruleTypes = assemblies.SelectMany(SafeTypes)
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IPluralRule).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null)
            .Distinct();
        foreach (var type in ruleTypes)
        {
            services.AddSingleton(typeof(IPluralRule), type);
        }

        services.TryAddSingleton<PluralRuleRegistry>();
        services.TryAddSingleton<MessageFormat>();
        services.TryAddSingleton<ITenantTranslationOverrides, TenantTranslationOverrides>();
        services.TryAddSingleton<ILanguagePreferences, LanguagePreferences>();
        services.TryAddScoped<CurrentLanguage>();
        services.TryAddScoped<ICurrentLanguage>(sp => sp.GetRequiredService<CurrentLanguage>());
        services.TryAddScoped<ITranslator, Translator>();

        // FluentValidation: domyślne komunikaty walidatorów z katalogu (klucze validation.{NazwaWalidatora}), kultura z CurrentUICulture żądania.
        ValidatorOptions.Global.LanguageManager = new CatalogLanguageManager(catalog);
        return services;
    }

    private static Type[] SafeTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null).ToArray()!;
        }
    }
}

/// <summary>Komunikaty FluentValidation z katalogu tłumaczeń (szablony w składni FV: <c>{PropertyName}</c>, <c>{MaxLength}</c>…); brak klucza → wbudowany komunikat FV.</summary>
internal sealed class CatalogLanguageManager(TranslationCatalog catalog) : LanguageManager
{
    public override string GetString(string key, CultureInfo? culture = null)
    {
        var name = culture is null || string.IsNullOrEmpty(culture.Name) ? CultureInfo.CurrentUICulture.Name : culture.Name;
        foreach (var language in JezykSupport.Chain(string.IsNullOrEmpty(name) ? catalog.DefaultLanguage : name, catalog.DefaultLanguage))
        {
            if (catalog.TryGet(language, "validation." + key, out var template))
            {
                return template;
            }
        }

        return base.GetString(key, culture);
    }
}
