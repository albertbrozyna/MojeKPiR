using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Symulacje;

namespace MojeKpir.Application.Symulacje;

/// <summary>Symulacje „co jeśli” (etap 21, ADR-110). Niczego nie zapisują.</summary>
public sealed class SymulacjeModule : IModule
{
    public string Name => "Symulacje";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISposobFinansowania, ZakupZaGotowke>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISposobFinansowania, ZakupNaKredyt>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISposobFinansowania, LeasingOperacyjny>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISposobFinansowania, LeasingFinansowy>());
    }
}

public static class SymulacjeRuleKeys
{
    public static readonly RuleKey<ZasadyLeasingu> Leasing = new("leasing.zasady");
}

internal sealed class SymulacjeRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(SymulacjeRuleKeys.Leasing.Name, typeof(ZasadyLeasingu), "Leasing: najkrótsza umowa, przy której opłaty są kosztem", "zasady")];
}

internal sealed class SymulacjeNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items => [new("symulator-zakupu", "Symulator zakupu", "/symulacje/zakup", "shopping_cart", "pit.odczyt", 31, "PIT")];
}
