using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Application.Rozrachunki;

/// <summary>Moduł rozrachunków (etap 11a, ADR-033): należności, zobowiązania i płatności; handlery, metadane i raport dochodzą ze skanowania assembly.</summary>
public sealed class RozrachunkiModule : IModule
{
    public string Name => "Rozrachunki";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton(new FormaPlatnosci("przelew", 10));
        services.AddSingleton(new FormaPlatnosci("gotowka", 20));
        services.AddSingleton(new FormaPlatnosci("karta", 30));
        services.AddSingleton(new FormaPlatnosci("blik", 40));
        services.AddSingleton(new FormaPlatnosci(FormaPlatnosci.Inna, 90));
        services.AddSingleton(new FormaPlatnosci(FormaPlatnosci.Kompensata, 100, DoWyboru: false));
        services.AddScoped<RozrachunkiDokumentow>();
        services.AddScoped<PrzypisywaniePlatnosci>();
    }
}

internal sealed class RozrachunkiPermissionProvider : IPermissionProvider
{
    public string Modul => "Rozrachunki";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("rozrachunki", "odczyt", "Podgląd należności, zobowiązań i płatności"),
        new("platnosci", "edycja", "Rejestrowanie, przypisywanie i anulowanie płatności, potrącenia, ręczne rozrachunki"),
    ];
}

internal sealed class RozrachunkiNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("rozrachunki", "Rozrachunki", "/rozrachunki", "account_balance_wallet", "rozrachunki.odczyt", 7, "Dokumenty"),
        new("platnosci", "Płatności", "/platnosci", "payments", "rozrachunki.odczyt", 8, "Dokumenty"),
    ];
}
