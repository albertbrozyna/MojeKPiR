using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Application.Przelewy;

public static class PrzelewyDependencyInjection
{
    /// <summary>Paczki przelewów (etap 11c, ADR-098): formaty plików, reguły sprawdzenia i rodzaje przelewów ze wszystkich assembly — nowy to nowa klasa, także w pluginie.</summary>
    internal static IServiceCollection AddPrzelewyApplication(this IServiceCollection services, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Scan(s => s.FromAssemblies(assemblies).AddClasses(c => c.AssignableTo<IFormatPaczkiPrzelewow>(), publicOnly: false).As<IFormatPaczkiPrzelewow>().WithSingletonLifetime());
        services.Scan(s => s.FromAssemblies(assemblies).AddClasses(c => c.AssignableTo<IWeryfikacjaPrzedPlatnoscia>(), publicOnly: false).As<IWeryfikacjaPrzedPlatnoscia>().WithScopedLifetime());
        services.Scan(s => s.FromAssemblies(assemblies).AddClasses(c => c.AssignableTo<IEwidencjaWplatPodatku>(), publicOnly: false).As<IEwidencjaWplatPodatku>().WithScopedLifetime());
        services.Scan(s => s.FromAssemblies(assemblies).AddClasses(c => c.AssignableTo<IRodzajPrzelewuPaczki>(), publicOnly: false).As<IRodzajPrzelewuPaczki>().WithScopedLifetime());
        services.AddSingleton<RejestrFormatowPaczek>();
        services.AddScoped<RejestrSprawdzen>();
        services.AddScoped<RejestrRodzajowPrzelewow>();
        services.AddScoped<SilnikPrzelewow>();
        services.AddScoped<PaczkiPrzelewowSerwis>();
        return services;
    }
}

internal sealed class PrzelewyPermissionProvider : IPermissionProvider
{
    public string Modul => "Przelewy";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("przelewy", "odczyt", "Podgląd paczek przelewów, wyników sprawdzenia i ustawień"),
        new("przelewy", "przygotuj", "Przygotowanie i sprawdzanie paczek przelewów, anulowanie, oznaczanie jako zrealizowane"),
        new("przelewy", "generuj", "Tworzenie i pobieranie pliku przelewów do banku", PermissionTags.TylkoWlasciciel),
        new("przelewy", "akceptuj-ryzyko", "Akceptacja ryzyka przelewu, który nie przeszedł sprawdzenia", PermissionTags.TylkoWlasciciel),
        new("przelewy", "ustawienia", "Zmiana ustawień przelewów (obowiązkowe sprawdzenie, wagi, rachunek ZUS)", PermissionTags.TylkoWlasciciel),
    ];
}

internal sealed class PrzelewyNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items => [new("przelewy", "Przelewy", "/przelewy", "send_money", "przelewy.odczyt", 13, "Dokumenty")];
}
