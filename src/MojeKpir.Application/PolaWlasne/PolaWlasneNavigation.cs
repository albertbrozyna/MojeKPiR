using MojeKpir.Application.Navigation;

namespace MojeKpir.Application.PolaWlasne;

/// <summary>Pozycja menu ekranu zarządzania definicjami pól własnych (ADR-044, ADR-046); wymaga uprawnienia zarządzania.</summary>
internal sealed class PolaWlasneNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("pola-wlasne", "Pola własne", "/ustawienia/pola-wlasne", "tune", "pola-wlasne.zarzadzanie", 27, "Ustawienia"),
    ];
}
