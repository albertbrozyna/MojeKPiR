using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Messaging.Behaviors;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Biuro;
using MojeKpir.Application.Demo;
using MojeKpir.Application.Identity;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Zalaczniki;
using Scrutor;

namespace MojeKpir.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration, ModuleCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(catalog);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IIdGenerator, GuidV7IdGenerator>();
        services.TryAddScoped<IDispatcher, Dispatcher>();
        services.TryAddScoped<IActionCatalog, ActionCatalog>();
        services.TryAddScoped<Abstractions.Metadata.FormMetadataCatalog>();
        services.TryAddScoped<ActionResourceTypes>();
        services.TryAddScoped<Akcje.AkcjeWlasneHandlers>();

        services.Scan(scan => scan
            .FromAssemblies(catalog.Assemblies)
            .AddClasses(c => c.AssignableToAny(typeof(IRequestHandler<,>), typeof(FluentValidation.IValidator<>), typeof(IActionProvider<>), typeof(IActionResourceDescriptor), typeof(IActionDefinitionSource), typeof(IActionCustomizer), typeof(Akcje.ICustomActionHandler), typeof(UkladyUI.IUkladZasob), typeof(UkladyUI.IUkladyUiApplier), typeof(Abstractions.Metadata.IFieldMetadataProvider<>), typeof(Abstractions.Metadata.IListMetadataProvider<>), typeof(IEventHandler<>), typeof(IRecurringJob), typeof(Firmy.IUstawienieFirmyGuard), typeof(Firmy.IFirmaQueries), typeof(Firmy.IWartosciUstawienia), typeof(Firmy.IDanePodatnikaQueries), typeof(Firmy.IRodzajUlgi), typeof(Kontrahenci.IKontrahenciQueries), typeof(Katalog.IJednostkaMiaryZrodlo), typeof(Slowniki.ISlownikZrodlo), typeof(Dokumenty.INumeracjaService), typeof(Kpir.Autoksiegowanie.IPostingRule), typeof(Ksef.Uzgodnienie.IRegulaRoznicyKsef)), publicOnly: false)
            .UsingRegistrationStrategy(RegistrationStrategy.Append)
            .AsImplementedInterfaces()
            .WithScopedLifetime());

        services.TryAddScoped<UkladyUI.UkladZasoby>();
        services.TryAddScoped<Firmy.StawkiRyczaltu>();
        services.TryAddScoped<Kpir.KpirWzorKontekst>();
        services.TryAddScoped<Kpir.KpirSpisKontekst>();
        services.TryAddScoped<Kpir.KpirEwidencjeKontekst>();
        services.TryAddScoped<Kpir.Autoksiegowanie.RejestrReguKsiegowania>();
        services.TryAddScoped<Kpir.Autoksiegowanie.AutoksiegowanieDokumentow>();
        services.TryAddScoped<Kpir.Autoksiegowanie.KsiegowanieKasowe>();
        services.TryAddScoped<Kpir.Autoksiegowanie.DopasowanieKasowe>();
        services.TryAddScoped<Kpir.Autoksiegowanie.UplywTerminuKasowego>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<Kpir.Autoksiegowanie.IZrodloDokumentowKsiegowania, Kpir.Autoksiegowanie.UjeciaKasoweDoKsiegowania>());
        services.TryAddScoped<Kpir.Autoksiegowanie.KwotyZDokumentu>();
        services.TryAddScoped<SrodkiTrwale.SrodkiTrwaleKontekst>();

        // Rejestr słowników (ADR-068) jest częścią rdzenia: korzysta z niego typ pola własnego „slownik” niezależnie od włączonych modułów.
        services.TryAddScoped<Slowniki.RejestrSlownikow>();

        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(UnitOfWorkBehavior<,>));

        services.Configure<Firmy.FirmyOptions>(configuration.GetSection(Firmy.FirmyOptions.Section));
        PolaWlasne.PolaWlasneDependencyInjection.AddPolaWlasneApplication(services, catalog.Assemblies);
        services.AddTlumaczeniaApplication(configuration, catalog.Assemblies);
        services.AddZalacznikiApplication(configuration);
        Wyciagi.WyciagiDependencyInjection.AddWyciagiApplication(services, configuration, catalog.Assemblies);
        Przelewy.PrzelewyDependencyInjection.AddPrzelewyApplication(services, catalog.Assemblies);
        Ocr.OcrDependencyInjection.AddOcrApplication(services, configuration, catalog.Assemblies);
        Wymiana.WymianaDependencyInjection.AddWymianaApplication(services, configuration, catalog.Assemblies);
        services.AddRaportyApplication(configuration, catalog.Assemblies);
        services.AddKalendarzApplication(configuration, catalog.Assemblies);
        services.AddJpkApplication(catalog.Assemblies);
        services.AddBiuroApplication();
        Backup.BackupDependencyInjection.AddBackupApplication(services, configuration, catalog.Assemblies);
        RaportZgodnosci.RaportZgodnosciDependencyInjection.AddRaportZgodnosciApplication(services, configuration, catalog.Assemblies);
        ZdrowieKsiegi.ZdrowieKsiegiDependencyInjection.AddZdrowieKsiegiApplication(services, configuration, catalog.Assemblies);
        Pulpit.PulpitDependencyInjection.AddPulpitApplication(services, catalog.Assemblies);
        SrodkiTrwale.SrodkiTrwaleDependencyInjection.AddSrodkiTrwaleApplication(services, configuration);
        services.AddDemoApplication(configuration, catalog.Assemblies);
        Dodatki.DodatkiDependencyInjection.AddDodatkiApplication(services, catalog.Assemblies);
        services.AddIdentityApplication(configuration);
        services.AddTenancyApplication(configuration, catalog);

        foreach (var module in catalog.Modules)
        {
            module.AddServices(services, configuration);
        }

        services.AddSingleton(catalog);
        return services;
    }

    /// <summary>Wywoływane przy starcie: każde żądanie ma dokładnie jeden handler.</summary>
    public static void ValidateHandlerRegistrations(IServiceCollection services, ModuleCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(catalog);

        var requestTypes = catalog.Assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false }
                && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)));

        var errors = new List<string>();
        foreach (var request in requestTypes)
        {
            var response = request.GetInterfaces().First(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)).GetGenericArguments()[0];
            var handlerType = typeof(IRequestHandler<,>).MakeGenericType(request, response);
            var count = services.Count(d => d.ServiceType == handlerType);
            if (count != 1)
            {
                errors.Add($"{request.Name}: {count} handlerów");
            }
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException("Błędna rejestracja handlerów — " + string.Join("; ", errors));
        }
    }
}
