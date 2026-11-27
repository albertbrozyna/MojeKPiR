using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Extensibility.SampleModule;

/// <summary>Moduł rejestruje własne uprawnienia w katalogu bez edycji rdzenia (SPEC §9.9).</summary>
public sealed class SamplePermissionProvider : IPermissionProvider
{
    public string Modul => "Sample";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("probka", "odczyt", "Podgląd próbek"),
        new("probka", "edytuj", "Edycja próbek"),
        new("probka", "usun", "Usuwanie próbek", PermissionTags.TylkoWlasciciel),
    ];
}
