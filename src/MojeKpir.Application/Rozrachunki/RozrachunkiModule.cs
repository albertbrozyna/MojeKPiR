using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Kpir.Autoksiegowanie;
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
        services.AddSingleton(new FormaPlatnosci("gotowka", 20, PozaRachunkiem: true));
        services.AddSingleton(new FormaPlatnosci("karta", 30));
        services.AddSingleton(new FormaPlatnosci("blik", 40));
        services.AddSingleton(new FormaPlatnosci(FormaPlatnosci.Inna, 90));
        services.AddSingleton(new FormaPlatnosci(FormaPlatnosci.Kompensata, 100, DoWyboru: false));
        services.AddSingleton(new RodzajPisma("wezwanie", WezwanieTypDokumentu.KodTypu, NaliczaObciazenie: false, 10));
        services.AddSingleton(new RodzajPisma("wezwanie_ostateczne", WezwanieTypDokumentu.KodTypu, NaliczaObciazenie: false, 20));
        services.AddSingleton(new RodzajPisma("nota_odsetkowa", NotaOdsetkowaTypDokumentu.KodTypu, NaliczaObciazenie: true, 30));
        services.AddSingleton(new RodzajOdsetek(RodzajOdsetek.Handlowe, WindykacjaRuleKeys.OdsetkiHandlowe, ZRekompensata: true, 10));
        services.AddSingleton(new RodzajOdsetek("handlowe_leczniczy", WindykacjaRuleKeys.OdsetkiHandloweLeczniczy, ZRekompensata: true, 20));
        services.AddSingleton(new RodzajOdsetek(RodzajOdsetek.Ustawowe, WindykacjaRuleKeys.OdsetkiUstawowe, ZRekompensata: false, 30));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, NotaOdsetkowaTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, WezwanieTypDokumentu>());
        services.AddScoped<IOstrzezeniePlatnosci, LimitGotowki>();
        services.AddScoped<OstrzezeniaPlatnosci>();
        services.AddScoped<WartoscTransakcji>();
        services.AddScoped<NaliczanieWindykacji>();
        services.AddScoped<SkladaniePism>();
        services.AddScoped<PdfPismaService>();
        services.AddScoped<RozrachunkiDokumentow>();
        services.AddScoped<PrzypisywaniePlatnosci>();
        services.AddScoped<RozliczanieRoznicKursowych>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPodstawaRoznicKursowych, FakturyPodstawaRoznic>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPodstawaRoznicKursowych, ZakupyPodstawaRoznic>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IZrodloDokumentowKsiegowania, RozniceDoKsiegowania>());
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
