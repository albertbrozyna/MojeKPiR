using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Plugin.Hello;

/// <summary>Punkt wejścia pluginu; handlery, walidatory i dostawcy są rejestrowani skanowaniem assembly przez rdzeń.</summary>
public sealed class HelloModule : IModule
{
    public string Name => "Hello";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        // Tu rejestruje się wyłącznie usługi specyficzne dla pluginu.
    }
}

/// <summary>Uprawnienia pluginu trafiają do katalogu uprawnień i szablonów ról bez edycji rdzenia.</summary>
public sealed class HelloPermissionProvider : IPermissionProvider
{
    public string Modul => "Hello";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("hello", "odczyt", "Podgląd powitania"),
        new("hello", "edytuj", "Zmiana powitania"),
    ];
}
