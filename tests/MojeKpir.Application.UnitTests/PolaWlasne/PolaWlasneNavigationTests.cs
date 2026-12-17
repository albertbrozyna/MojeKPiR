using MojeKpir.Application.Navigation;

namespace MojeKpir.Application.UnitTests.PolaWlasne;

public sealed class PolaWlasneNavigationTests
{
    private static NavigationItem Pozycja() =>
        typeof(NavigationCatalog).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(INavigationProvider).IsAssignableFrom(t))
            .Where(t => t.GetConstructor(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, Type.EmptyTypes) is not null) // dostawcy zależni od DI (np. ekrany dodatków) pomijani
            .Select(t => (INavigationProvider)Activator.CreateInstance(t, nonPublic: true)!)
            .SelectMany(p => p.Items)
            .Single(i => i.Kod == "pola-wlasne");

    [Fact]
    public void Pozycja_menu_wymaga_uprawnienia_zarzadzania_i_wskazuje_ekran_ustawien()
    {
        var item = Pozycja();

        item.Sciezka.ShouldBe("/ustawienia/pola-wlasne");
        item.WymaganeUprawnienie.ShouldBe("pola-wlasne.zarzadzanie");
        item.Grupa.ShouldBe("Ustawienia");
    }
}
