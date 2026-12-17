using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Plugin.Notatki;

/// <summary>Punkt wejścia dodatku; handlery, walidatory, endpointy, uprawnienia i ekrany rdzeń znajduje skanowaniem assembly.</summary>
public sealed class NotatkiModule : IModule
{
    /// <summary>Identyfikator dodatku — taki sam jak <c>id</c> w plugin.json (rozdziela dane w magazynie i klucze układów).</summary>
    public const string Id = "mojekpir.notatki";

    public string Name => "Notatki";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        // Tu rejestruje się wyłącznie usługi specyficzne dla dodatku.
    }
}

/// <summary>Uprawnienia dodatku (muszą być zadeklarowane w plugin.json); odczyt trafia do wszystkich ról, edycja do ról edycyjnych.</summary>
public sealed class NotatkiPermissionProvider : IPermissionProvider
{
    public string Modul => "Notatki";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("notatki", "odczyt", "Podgląd notatek"),
        new("notatki", "edytuj", "Dodawanie, zmiana i usuwanie notatek"),
    ];
}
