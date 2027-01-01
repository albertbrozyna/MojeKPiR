using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Pojazdy;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.Pojazdy;

/// <summary>Moduł pojazdów (etap 10b, ADR-091). Na VAT, księgę i amortyzację wpływa wyłącznie przez rejestry <see cref="IObiektKosztu"/> i <see cref="IOgraniczenieAmortyzacji"/>.</summary>
public sealed class PojazdyModule : IModule
{
    public string Name => "Pojazdy";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<RegulyPojazdowDostep>();
        services.AddScoped<PojazdOdczyt>();
        services.AddScoped<PojazdKontekst>();
        services.AddScoped<WyliczanieKorektVatPojazdu>();
        services.AddScoped<HarmonogramLeasingu>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IObiektKosztu, PojazdObiektKosztu>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOgraniczenieAmortyzacji, LimitAmortyzacjiPojazdu>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IZrodloTerminowFirmy, ZrodloTerminowVat26>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IZrodloTerminowFirmy, ZrodloTerminowLeasingu>());
    }
}

/// <summary>Klucze reguł pojazdów — wartości wyłącznie w danych <c>Reguly/Dane/pojazdy/pojazdy.json</c>.</summary>
public static class PojazdyRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<LimitWartosciPojazdu>> Limity = new("pojazdy.limity");
    public static readonly RuleKey<IReadOnlyList<RodzajPojazdu>> Rodzaje = new("pojazdy.rodzaje");
    public static readonly RuleKey<IReadOnlyList<TytulPojazdu>> Tytuly = new("pojazdy.tytuly");
    public static readonly RuleKey<IReadOnlyList<WydatekPojazdu>> Wydatki = new("pojazdy.wydatki");
    public static readonly RuleKey<IReadOnlyList<PodstawaWylacznosci>> Podstawy = new("pojazdy.podstawy");
    public static readonly RuleKey<ZasadyPojazdow> Zasady = new("pojazdy.zasady");
    public static readonly RuleKey<ZasadyKorektyVatPojazdu> KorektaVat = new("pojazdy.korekta_vat");
}

internal sealed class PojazdyRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(PojazdyRuleKeys.Limity.Name, typeof(IReadOnlyList<LimitWartosciPojazdu>), "Limity wartości samochodu osobowego wg napędu i emisji", "PLN"),
        new(PojazdyRuleKeys.Rodzaje.Name, typeof(IReadOnlyList<RodzajPojazdu>), "Rodzaje pojazdów i ich kwalifikacja w PIT i VAT", "słownik"),
        new(PojazdyRuleKeys.Tytuly.Name, typeof(IReadOnlyList<TytulPojazdu>), "Podstawy używania pojazdu w działalności", "słownik"),
        new(PojazdyRuleKeys.Wydatki.Name, typeof(IReadOnlyList<WydatekPojazdu>), "Rodzaje wydatków na pojazd i ich ograniczenia", "słownik"),
        new(PojazdyRuleKeys.Podstawy.Name, typeof(IReadOnlyList<PodstawaWylacznosci>), "Podstawy uznania pojazdu za używany wyłącznie w działalności", "słownik"),
        new(PojazdyRuleKeys.Zasady.Name, typeof(ZasadyPojazdow), "Procenty dla użytku mieszanego, limit składek i dzień VAT-26", "zasady"),
        new(PojazdyRuleKeys.KorektaVat.Name, typeof(ZasadyKorektyVatPojazdu), "Okres korekty VAT po zmianie sposobu używania samochodu", "zasady"),
    ];
}

internal sealed class PojazdyPermissionProvider : IPermissionProvider
{
    public string Modul => "Pojazdy";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("pojazdy", "odczyt", "Podgląd pojazdów, rozliczenia wydatków i ewidencji przebiegu"),
        new("pojazdy", "edycja", "Dodawanie i zmiana pojazdów, sposobu używania i informacji VAT-26"),
        new("pojazdy", "przebieg", "Prowadzenie i zamykanie ewidencji przebiegu"),
    ];
}

internal sealed class PojazdyNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items => [new("pojazdy", "Pojazdy", "/pojazdy", "directions_car", "pojazdy.odczyt", 16, "Księgowość")];
}
