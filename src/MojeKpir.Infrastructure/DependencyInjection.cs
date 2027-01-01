using MojeKpir.Infrastructure.Biuro;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Infrastructure.Akcje;
using MojeKpir.Infrastructure.Backup;
using MojeKpir.Infrastructure.SrodkiTrwale;
using MojeKpir.Infrastructure.Demo;
using MojeKpir.Infrastructure.Agent;
using MojeKpir.Infrastructure.Jpk;
using MojeKpir.Infrastructure.Kalendarz;
using MojeKpir.Infrastructure.Kontrahenci.Weryfikacje;
using MojeKpir.Infrastructure.KursyWalut;
using MojeKpir.Infrastructure.Ocr;
using MojeKpir.Infrastructure.Tlumaczenia;
using MojeKpir.Infrastructure.Webhooki;
using MojeKpir.Infrastructure.Wyciagi;
using MojeKpir.Infrastructure.RaportZgodnosci;
using MojeKpir.Infrastructure.Wymiana;
using MojeKpir.Infrastructure.Health;
using MojeKpir.Infrastructure.Identity;
using MojeKpir.Infrastructure.Jobs;
using MojeKpir.Infrastructure.Katalog;
using MojeKpir.Infrastructure.Kpir;
using MojeKpir.Infrastructure.Ksef;
using MojeKpir.Infrastructure.Slowniki;
using MojeKpir.Infrastructure.Messaging;
using MojeKpir.Infrastructure.Messaging.Outbox;
using MojeKpir.Infrastructure.Pdf.QuestPdf;
using MojeKpir.Infrastructure.Pit;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.Persistence.Interceptors;
using MojeKpir.Infrastructure.Dokumenty;
using MojeKpir.Infrastructure.Firmy;
using MojeKpir.Infrastructure.Kontrahenci;
using MojeKpir.Infrastructure.Pojazdy;
using MojeKpir.Infrastructure.Ryczalt;
using MojeKpir.Infrastructure.PolaWlasne;
using MojeKpir.Infrastructure.Tenancy;
using MojeKpir.Infrastructure.UkladyUI;
using MojeKpir.Infrastructure.Wyglad;
using MojeKpir.Infrastructure.Dodatki;
using MojeKpir.Infrastructure.Raporty;
using MojeKpir.Infrastructure.Rozrachunki;
using MojeKpir.Infrastructure.Vat;
using MojeKpir.Infrastructure.Zus;
using MojeKpir.Infrastructure.Zalaczniki;

namespace MojeKpir.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, ModuleCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(catalog);

        var assemblies = catalog.Assemblies.Append(typeof(DependencyInjection).Assembly).Distinct().ToList();
        services.AddSingleton(new ModelAssemblies(assemblies));
        services.AddSingleton(new EventContractRegistry(Domain.AssemblyReference.Assembly.AsEnumerable().Concat(assemblies)));
        services.AddSingleton<EventSerializer>();
        services.AddSingleton<DomainEventsToOutboxInterceptor>();

        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            // Odczyt leniwy (nie przy rejestracji), żeby testy mogły podmienić ConnectionStrings:App po AddInfrastructure.
            var connectionString = configuration.GetConnectionString("App")
                ?? throw new InvalidOperationException("Brak ConnectionStrings:App (rola mojekpir_app).");
            options
                .UseNpgsql(connectionString)
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(
                    sp.GetRequiredService<DomainEventsToOutboxInterceptor>(),
                    sp.GetRequiredService<TenantConnectionInterceptor>(),
                    sp.GetRequiredService<TenantSaveChangesInterceptor>(),
                    sp.GetRequiredService<MojeKpir.Infrastructure.Biuro.BiuroConnectionInterceptor>());
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped(typeof(MojeKpir.Application.Abstractions.Messaging.IPipelineBehavior<,>), typeof(PolaczenieZapytaniaBehavior<,>));
        services.AddIdentityInfrastructure(configuration);
        services.AddTenancyInfrastructure(configuration);
        services.AddFirmyInfrastructure();
        services.AddKontrahenciInfrastructure();
        services.AddAkcjeInfrastructure();
        services.AddUkladyUiInfrastructure();
        services.AddWygladInfrastructure();
        services.AddRaportyWlasneInfrastructure();
        services.AddDodatkiInfrastructure();
        services.AddWebhookiInfrastructure(configuration);
        services.AddKalendarzInfrastructure();
        services.AddBiuroInfrastructure();
        services.AddAgentInfrastructure();
        services.AddTlumaczeniaInfrastructure();
        services.AddWyciagiInfrastructure();
        Przelewy.PrzelewyInfrastructureExtensions.AddPrzelewyInfrastructure(services);
        Cykliczne.CykliczneInfrastructureExtensions.AddCykliczneInfrastructure(services);
        services.AddKursyWalutInfrastructure();
        services.AddWeryfikacjeInfrastructure();
        services.AddKatalogInfrastructure();
        services.AddKpirInfrastructure();
        services.AddSpisyKpirInfrastructure();
        services.AddFakturyInfrastructure();
        services.AddWydrukiInfrastructure();
        services.AddPdf();
        services.AddZakupyInfrastructure();
        services.AddVatInfrastructure();
        services.AddRozrachunkiInfrastructure();
        services.AddZusInfrastructure();
        services.AddPitInfrastructure();
        services.AddEwidencjeKpirInfrastructure();
        services.AddAutoksiegowanieKpirInfrastructure();
        services.AddSrodkiTrwaleInfrastructure();
        services.AddPojazdyInfrastructure();
        services.AddRyczaltInfrastructure();
        services.AddJpkInfrastructure();
        services.AddKsefInfrastructure();
        services.AddSlownikiInfrastructure();
        services.AddOcrInfrastructure();
        services.AddWymianaInfrastructure();
        services.AddRaportZgodnosciInfrastructure();
        ZdrowieKsiegi.ZdrowieKsiegiInfrastructureExtensions.AddZdrowieKsiegiInfrastructure(services);
        services.Configure<MojeKpir.Application.Akcje.WebhookOptions>(configuration.GetSection(MojeKpir.Application.Akcje.WebhookOptions.Section));
        services.AddPolaWlasneInfrastructure();
        services.AddDokumentyInfrastructure();
        services.AddZalacznikiInfrastructure();
        services.AddRaportyInfrastructure();
        services.AddBackupInfrastructure();
        services.AddDemoInfrastructure();

        services.Configure<OutboxOptions>(configuration.GetSection(OutboxOptions.Section));
        services.AddSingleton<OutboxMetryki>();
        services.AddSingleton<OutboxRunner>();
        services.AddSingleton<IRecurringJob, RetencjaOutboxaJob>();
        services.Configure<Tenancy.IdempotencjaOptions>(configuration.GetSection(Tenancy.IdempotencjaOptions.Section));
        services.AddSingleton<IRecurringJob, Tenancy.RetencjaIdempotencjiJob>();
        services.AddHostedService<OutboxProcessor>();

        services.Configure<CursorOptions>(configuration.GetSection(CursorOptions.Section));
        services.AddSingleton<ICursorCodec, CursorCodec>();

        using (var sp = services.BuildServiceProvider())
        {
            var jobs = sp.GetServices<IRecurringJob>().ToList();
            services.AddQuartzWithPersistentStore(configuration, jobs);
        }

        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"])
            .AddCheck<OutboxLagHealthCheck>("outbox-lag", failureStatus: HealthStatus.Degraded, tags: ["ready"]);

        return services;
    }

    private static IEnumerable<Assembly> AsEnumerable(this Assembly assembly)
    {
        yield return assembly;
    }
}
