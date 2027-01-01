using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Application.Zus;

/// <summary>Moduł ZUS (etap 09a, ADR-081): rejestry wariantów składek społecznych i składki zdrowotnej oraz wyliczenia.</summary>
public sealed class ZusModule : IModule
{
    public string Name => "Zus";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IWariantSkladekSpolecznych, PelnyZus>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IWariantSkladekSpolecznych, PreferencyjnyZus>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IWariantSkladekSpolecznych, MalyZusPlus>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IWariantSkladekSpolecznych, UlgaNaStartZus>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IWariantSkladekSpolecznych, WakacjeSkladkowe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IWariantSkladekSpolecznych, ZawieszenieZus>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISkladkaZdrowotnaStrategy, ZdrowotnaSkala>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISkladkaZdrowotnaStrategy, ZdrowotnaLiniowy>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISkladkaZdrowotnaStrategy, ZdrowotnaRyczalt>());
        services.AddScoped<LiczenieZus>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<Kalendarz.IZrodloTerminowFirmy, ZrodloTerminowZus>());
    }
}

public static class ZusRuleKeys
{
    public static readonly RuleKey<ZasadySkladekZus> Zasady = new("zus.zasady_skladek");
    public static readonly RuleKey<KwotyRoczneZus> Kwoty = new("zus.kwoty_roczne");
    public static readonly RuleKey<FunduszeZus> Fundusze = new("zus.fundusze");
    public static readonly RuleKey<ZdrowotnaOdDochoduZasady> Zdrowotna = new("zus.zdrowotna");
    public static readonly RuleKey<ZdrowotnaRyczaltZasady> ZdrowotnaRyczalt = new("zus.zdrowotna_ryczalt");
}

internal sealed class ZusRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(ZusRuleKeys.Zasady.Name, typeof(ZasadySkladekZus), "Składki ZUS: stopy, podstawy, ulgi, limity i termin", "zasady"),
        new(ZusRuleKeys.Kwoty.Name, typeof(KwotyRoczneZus), "Składki ZUS: minimalne i prognozowane przeciętne wynagrodzenie na rok", "zasady"),
        new(ZusRuleKeys.Fundusze.Name, typeof(FunduszeZus), "Fundusz Pracy i Fundusz Solidarnościowy: stopy z ustawy budżetowej", "zasady"),
        new(ZusRuleKeys.Zdrowotna.Name, typeof(ZdrowotnaOdDochoduZasady), "Składka zdrowotna od dochodu (skala, podatek liniowy) na rok składkowy", "zasady"),
        new(ZusRuleKeys.ZdrowotnaRyczalt.Name, typeof(ZdrowotnaRyczaltZasady), "Składka zdrowotna przy ryczałcie: progi przychodu i podstawa", "zasady"),
    ];
}

internal sealed class ZusPermissionProvider : IPermissionProvider
{
    public string Modul => "Zus";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("zus", "odczyt", "Podgląd składek ZUS, wpłat i rozliczenia rocznego składki zdrowotnej"),
        new("zus", "edycja", "Ustawienia ZUS i rejestrowanie wpłat"),
        new("zus", "zatwierdz", "Zatwierdzanie i korygowanie składek ZUS"),
    ];
}

internal sealed class ZusNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("zus-skladki", "Składki ZUS", "/zus/skladki", "health_and_safety", "zus.odczyt", 24, "ZUS"),
        new("zus-platnosci", "Wpłaty do ZUS", "/zus/platnosci", "payments", "zus.odczyt", 25, "ZUS"),
        new("zus-ustawienia", "Ustawienia ZUS", "/zus/ustawienia", "tune", "zus.odczyt", 26, "ZUS"),
    ];
}

/// <summary>„Wakacje składkowe” jako rodzaj ulgi firmy: okres ulgi to jeden pełny miesiąc.</summary>
internal sealed class WakacjeSkladkoweRodzaj : IRodzajUlgi
{
    public string Kod => WakacjeSkladkowe.KodUlgi;

    public string Nazwa => "Wakacje składkowe (zwolnienie za jeden miesiąc)";
}
