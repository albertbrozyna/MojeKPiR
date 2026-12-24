using MojeKpir.Application.Navigation;

namespace MojeKpir.Application.Biuro;

/// <summary>Menu: „Moje biura” (każdy zalogowany członek — lista biur zależy od członkostwa w biurze, nie w firmie) i „Dostęp biura” dla właściciela firmy.</summary>
internal sealed class BiuroNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("biuro", "Biuro rachunkowe", "/biuro", "business", null, 140, "Biuro"),
        new("dostep-biura", "Dostęp biura", "/ustawienia/dostep-biura", "business", "dostep-biura.odczyt", 130, "Ustawienia"),
    ];
}
