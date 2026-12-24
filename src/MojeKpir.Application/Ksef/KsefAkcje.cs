using MojeKpir.Application.Abstractions.Actions;

namespace MojeKpir.Application.Ksef;

/// <summary>Akcje ekranu KSeF: konfiguracja połączenia i zbiorcze zlecenie wysyłki.</summary>
internal sealed class PolaczenieKsefActionProvider : IActionProvider<PolaczenieKsefDto>
{
    public IEnumerable<ActionDefinition> GetActions(PolaczenieKsefDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        const string baza = "/api/v1/ksef";
        var brak = resource.Skonfigurowane ? null : "ksef.akcja.brak_polaczenia";
        var bezSieci = brak ?? (resource.Wlaczona ? null : "ksef.akcja.wylaczona");
        var bezTestu = brak ?? (resource.Wlaczona || resource.PobieranieWlaczone ? null : "ksef.akcja.wylaczona");
        yield return new ActionDefinition(new ResourceAction("konfiguruj", "ksef.akcja.konfiguruj", "PUT", $"{baza}/polaczenie"), "ksef.konfiguracja");
        yield return new ActionDefinition(new ResourceAction("testuj", "ksef.akcja.testuj", "POST", $"{baza}/polaczenie/test"), "ksef.konfiguracja", bezTestu);
        yield return new ActionDefinition(new ResourceAction("wyslij_oczekujace", "ksef.akcja.wyslij_oczekujace", "POST", $"{baza}/wyslij-oczekujace"), "ksef.wysylka", bezSieci);
        yield return new ActionDefinition(new ResourceAction("usun", "ksef.akcja.usun", "DELETE", $"{baza}/polaczenie", Confirm: "ksef.akcja.usun_potwierdz"), "ksef.konfiguracja", brak);
    }
}

internal sealed class PolaczenieKsefActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        KsefWysylkaSupport.TypPolaczenia, "KSeF — połączenie", typeof(PolaczenieKsefDto), _ => "-",
        [
            new ActionDescriptor("konfiguruj", "Zmień połączenie", "ksef.konfiguracja"), new ActionDescriptor("testuj", "Sprawdź połączenie", "ksef.konfiguracja"),
            new ActionDescriptor("wyslij_oczekujace", "Wyślij niewysłane faktury", "ksef.wysylka"), new ActionDescriptor("usun", "Usuń połączenie", "ksef.konfiguracja"),
        ]);
}

internal sealed class WysylkaKsefActionProvider : IActionProvider<WysylkaKsefDto>
{
    public IEnumerable<ActionDefinition> GetActions(WysylkaKsefDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var baza = $"/api/v1/ksef/wysylki/{resource.Id}";
        yield return new ActionDefinition(
            new ResourceAction("ponow", "ksef.akcja.ponow", "POST", $"{baza}/ponow", Confirm: "ksef.akcja.ponow_potwierdz"), "ksef.wysylka", resource.MoznaPonowic ? null : "ksef.ponowienie_niedozwolone");
        yield return new ActionDefinition(new ResourceAction("xml", "ksef.akcja.xml_wyslany", "GET", $"{baza}/xml"), "ksef.odczyt");
        yield return new ActionDefinition(new ResourceAction("upo", "ksef.akcja.upo", "GET", $"{baza}/upo"), "ksef.odczyt", resource.MaUpo ? null : "ksef.akcja.brak_upo");
        yield return new ActionDefinition(new ResourceAction("wizualizacja", "ksef.akcja.wizualizacja", "GET", $"/api/v1/faktury/{resource.FakturaId}/wizualizacja-ksef"), "faktury.odczyt");
    }
}

internal sealed class WysylkaKsefActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        KsefWysylkaSupport.TypWysylki, "KSeF — wysyłka", typeof(WysylkaKsefDto), w => ((WysylkaKsefDto)w).Id.ToString(),
        [
            new ActionDescriptor("ponow", "Ponów", "ksef.wysylka"), new ActionDescriptor("xml", "Pobierz wysłany plik XML", "ksef.odczyt"),
            new ActionDescriptor("upo", "Pobierz UPO", "ksef.odczyt"), new ActionDescriptor("wizualizacja", "Pobierz PDF z numerem KSeF", "faktury.odczyt"),
        ]);
}
