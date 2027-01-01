using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.Pit;

/// <summary>Moduł podatku dochodowego (etap 09b, ADR-082): formy opodatkowania i rodzaje odliczeń jako rejestry.</summary>
public sealed class PitModule : IModule
{
    public string Name => "Pit";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFormaPodatkuPit, FormaSkalaPit>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFormaPodatkuPit, FormaLiniowyPit>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IRodzajOdliczeniaPit, OdliczenieStratyPit>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IRodzajOdliczeniaPit, OdliczenieIkzePit>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IRodzajOdliczeniaPit, InneOdDochoduPit>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IRodzajOdliczeniaPit, InneOdPodatkuPit>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IRodzajOdliczeniaPit, InneOdPrzychoduPit>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFormaSymulacjiPit, SymulacjaSkala>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFormaSymulacjiPit, SymulacjaLiniowy>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFormaSymulacjiPit, SymulacjaRyczalt>());
        services.AddScoped<LiczeniePit>();
        services.AddScoped<SymulatorPit>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<Kalendarz.IZrodloTerminowFirmy, ZrodloTerminowPit>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<Kalendarz.IZrodloTerminowFirmy, ZrodloTerminowJpkPkpir>());
    }
}

public static class PitRuleKeys
{
    public static readonly RuleKey<SkalaPit> Skala = new("pit.skala");
    public static readonly RuleKey<LiniowyPit> Liniowy = new("pit.liniowy");
    public static readonly RuleKey<LimitZdrowotnejPit> LimitZdrowotnej = new("pit.limit_zdrowotnej");
    public static readonly RuleKey<TerminyPit> Terminy = new("pit.terminy");
    public static readonly RuleKey<StratyPit> Straty = new("pit.straty");
    public static readonly RuleKey<RyczaltPit> Ryczalt = new("pit.ryczalt");
}

internal sealed class PitRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(PitRuleKeys.Skala.Name, typeof(SkalaPit), "PIT: skala podatkowa", "zasady"),
        new(PitRuleKeys.Liniowy.Name, typeof(LiniowyPit), "PIT: stawka podatku liniowego", "zasady"),
        new(PitRuleKeys.LimitZdrowotnej.Name, typeof(LimitZdrowotnejPit), "PIT: roczny limit odliczenia składki zdrowotnej przy podatku liniowym", "zasady"),
        new(PitRuleKeys.Terminy.Name, typeof(TerminyPit), "PIT: terminy zaliczek i zeznania", "zasady"),
        new(PitRuleKeys.Straty.Name, typeof(StratyPit), "PIT: zasady odliczania strat z lat ubiegłych", "zasady"),
        new(PitRuleKeys.Ryczalt.Name, typeof(RyczaltPit), "Ryczałt: stawki, odliczenie składki zdrowotnej i limit przychodu", "zasady"),
    ];
}

internal sealed class PitPermissionProvider : IPermissionProvider
{
    public string Modul => "Pit";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("pit", "odczyt", "Podgląd zaliczek PIT, odliczeń, wpłat i rozliczenia rocznego"),
        new("pit", "edycja", "Odliczenia PIT i rejestrowanie wpłat"),
        new("pit", "zatwierdz", "Zatwierdzanie i korygowanie zaliczek PIT"),
        new("pit", "symulacja", "Zapisywanie i usuwanie scenariuszy symulatora form opodatkowania"),
    ];
}

internal sealed class PitNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("pit-zaliczki", "Zaliczki PIT", "/pit/zaliczki", "account_balance", "pit.odczyt", 27, "PIT"),
        new("pit-odliczenia", "Odliczenia i straty", "/pit/odliczenia", "savings", "pit.odczyt", 28, "PIT"),
        new("pit-wplaty", "Wpłaty PIT", "/pit/wplaty", "payments", "pit.odczyt", 29, "PIT"),
        new("pit-symulator", "Symulator form", "/pit/symulator", "compare_arrows", "pit.odczyt", 30, "PIT"),
    ];
}
