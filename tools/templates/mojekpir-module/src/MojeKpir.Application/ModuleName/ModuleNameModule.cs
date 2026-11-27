using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Application.ModuleName;

/// <summary>
/// Moduł ModuleName (szablon mojekpir-module): handlery, walidatory i endpointy są wykrywane skanowaniem assembly;
/// tu rejestrujemy wyłącznie usługi specyficzne dla modułu.
/// </summary>
public sealed class ModuleNameModule : IModule
{
    public string Name => "ModuleName";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
    }
}

/// <summary>Uprawnienia modułu w katalogu (ADR-016): zasób należy do tego modułu; nowe uprawnienia dopisuj tutaj, nie w rdzeniu.</summary>
internal sealed class ModuleNamePermissionProvider : IPermissionProvider
{
    public string Modul => "ModuleName";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("module-resource", "odczyt", "Podgląd zasobu module-resource"),
        new("module-resource", "edytuj", "Edycja zasobu module-resource"),
    ];
}
