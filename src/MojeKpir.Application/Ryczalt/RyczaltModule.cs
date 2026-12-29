using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Zus;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Ryczalt;

namespace MojeKpir.Application.Ryczalt;

/// <summary>
/// Moduł ryczałtu (etap 16a, ADR-038). Z rdzeniem łączą go tylko rejestry: <see cref="ICelKsiegowania"/> (faktury trafiają do ewidencji zamiast do KPiR),
/// <see cref="IPrzychodyEwidencji"/> (podstawa składki zdrowotnej) i <see cref="IZrodloTerminowFirmy"/>.
/// </summary>
public sealed class RyczaltModule : IModule
{
    public string Name => "Ryczalt";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<EwidencjaKontekst>();
        services.AddScoped<KsiegowanieEwidencji>();
        services.AddScoped<LiczenieRyczaltu>();
        services.AddScoped<Jpk.MiesiaceJpkEwp>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICelKsiegowania, CelEwidencjiPrzychodow>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPrzychodyEwidencji, PrzychodyZEwidencji>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IZrodloTerminowFirmy, ZrodloTerminowRyczaltu>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IZrodloTerminowFirmy, Jpk.ZrodloTerminowJpkEwp>());
    }
}

/// <summary>Klucze reguł ryczałtu — wartości wyłącznie w danych <c>Reguly/Dane/ryczalt</c>; stawki są w <c>pit.ryczalt</c>.</summary>
public static class RyczaltRuleKeys
{
    public static readonly RuleKey<WzorEwidencji> Ewidencja = new("ryczalt.ewidencja");
    public static readonly RuleKey<TerminyRyczaltu> Terminy = new("ryczalt.terminy");
    public static readonly RuleKey<WarunekKwartalny> Kwartalnie = new("ryczalt.kwartalnie");
}

internal sealed class RyczaltRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(RyczaltRuleKeys.Ewidencja.Name, typeof(WzorEwidencji), "Ewidencja przychodów: kolumny wzoru wg stawek", "zasady"),
        new(RyczaltRuleKeys.Terminy.Name, typeof(TerminyRyczaltu), "Ryczałt: terminy wpłat i zeznania PIT-28", "zasady"),
        new(RyczaltRuleKeys.Kwartalnie.Name, typeof(WarunekKwartalny), "Ryczałt: limit przychodu uprawniający do wpłat kwartalnych", "zasady"),
    ];
}

internal sealed class RyczaltPermissionProvider : IPermissionProvider
{
    public string Modul => "Ryczalt";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("ryczalt", "odczyt", "Podgląd ewidencji przychodów i rozliczeń ryczałtu"),
        new("ryczalt", "edycja", "Dodawanie, zmiana i usuwanie szkiców w ewidencji przychodów"),
        new("ryczalt", "ksieguj", "Księgowanie i stornowanie zapisów ewidencji przychodów"),
        new("ryczalt", "okresy", "Zamykanie i otwieranie miesięcy ewidencji przychodów"),
        new("ryczalt", "zatwierdz", "Zatwierdzanie i korygowanie ryczałtu za okres"),
    ];
}

internal sealed class RyczaltNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("ewidencja-przychodow", "Ewidencja przychodów", "/ewidencja-przychodow", "receipt_long", "ryczalt.odczyt", 15, "Księgowość"),
        new("jpk-ewp", "JPK_EWP", "/ewidencja-przychodow/jpk", "description", "jpk.odczyt", 16, "Księgowość"),
        new("ryczalt", "Ryczałt", "/ryczalt", "percent", "ryczalt.odczyt", 26, "PIT"),
    ];
}
