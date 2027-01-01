using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

/// <summary>Moduł VAT (etap 08a, ADR-032): zasady ujęcia w okresach i usługi pomocnicze; handlery, metadane i raport dochodzą ze skanowania assembly.</summary>
public sealed class VatModule : IModule
{
    public string Name => "Vat";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, KorektaZmniejszajacaVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, KorektaZwiekszajacaVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, KorektaZmniejszajacaZakupVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, MetodaKasowaVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, ZakupOdKasowegoVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, OgolnaSprzedazVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, OgolnaZakupVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, KorektaZagranicznaVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, SprzedazZagranicznaVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, ZakupZagranicznyVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, ZakupZagranicznyKasowyVat>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZasadaUjeciaVat, KorektaZakupuZagranicznegoVat>());
        services.AddScoped<UjecieDowodow>();
        services.AddScoped<VatKontekst>();
        services.AddScoped<EwidencjonowanieVat>();
        services.AddScoped<RozliczanieVat>();
        services.AddScoped<VatTerminyKontekst>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<Kalendarz.IZrodloTerminowFirmy, ZrodloTerminowVat>());
        services.AddScoped<Jpk.OznaczeniaJpkKontekst>();
        services.AddScoped<Ue.LiczenieVatUe>();
        services.AddScoped<Ue.OstrzezeniaRejestracjiUe>();
        services.AddScoped<Ue.TransakcjeUeZwolnionych>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<Kalendarz.IZrodloTerminowFirmy, Ue.ZrodloTerminowVatUe>());
        services.Configure<VatOptions>(configuration.GetSection(VatOptions.Section));
    }
}

/// <summary>Ustawienia monitora limitu zwolnienia — progi ostrzeżeń w procentach limitu.</summary>
public sealed class VatOptions
{
    public const string Section = "Vat";

    public decimal ProgOstrzezeniaLimitu { get; set; } = 80m;

    public decimal ProgAlarmuLimitu { get; set; } = 90m;
}

public static class VatRuleKeys
{
    public static readonly RuleKey<ZasadyRozliczeniaVat> Zasady = new("vat.zasady_rozliczenia");
}

internal sealed class VatRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(VatRuleKeys.Zasady.Name, typeof(ZasadyRozliczeniaVat), "Rozliczenie VAT: termin, zaokrąglenie, okno późniejszego odliczenia, terminy zwrotu", "zasady")];
}

internal sealed class VatPermissionProvider : IPermissionProvider
{
    public string Modul => "Vat";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("vat", "odczyt", "Podgląd ewidencji i rozliczeń VAT oraz limitu zwolnienia"),
        new("vat", "edycja", "Wskazywanie okresu ujęcia i uzupełnianie ewidencji VAT"),
        new("vat", "zatwierdz", "Zatwierdzanie i korygowanie rozliczeń VAT"),
    ];
}

internal sealed class VatNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("vat-ewidencja", "Ewidencja VAT", "/vat/ewidencja", "table_rows", "vat.odczyt", 20, "VAT"),
        new("vat-rozliczenia", "Rozliczenia VAT", "/vat/rozliczenia", "calculate", "vat.odczyt", 21, "VAT"),
        new("vat-wplaty", "Wpłaty VAT", "/vat/wplaty", "payments", "vat.odczyt", 24, "VAT"),
        new("vat-jpk", "JPK_V7", "/vat/jpk", "upload_file", "jpk.odczyt", 22, "VAT"),
    ];
}
