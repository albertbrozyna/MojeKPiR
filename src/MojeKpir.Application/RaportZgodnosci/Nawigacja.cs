using MojeKpir.Application.Navigation;

namespace MojeKpir.Application.RaportZgodnosci;

/// <summary>Pozycja menu „Raport zgodności” (etap 25c) — widoczna dla użytkowników z uprawnieniem przeglądania pakietów.</summary>
internal sealed class RaportZgodnosciNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items => [new("raport-zgodnosci", "Raport zgodności", "/raport-zgodnosci", "fact_check", "raport-zgodnosci.przegladaj", 50, "Raporty")];
}
