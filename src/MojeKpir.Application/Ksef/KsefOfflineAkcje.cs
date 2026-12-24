using MojeKpir.Application.Abstractions.Actions;

namespace MojeKpir.Application.Ksef;

internal sealed class FakturaOfflineActionProvider : IActionProvider<FakturaOfflineDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaOfflineDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var baza = $"/api/v1/ksef/offline/{resource.Id}";
        yield return new ActionDefinition(new ResourceAction("wizualizacja", "ksef.akcja.wizualizacja", "GET", $"/api/v1/faktury/{resource.FakturaId}/wizualizacja-ksef"), "faktury.odczyt");
        yield return new ActionDefinition(new ResourceAction("xml", "ksef.akcja.xml_wyslany", "GET", $"/api/v1/ksef/wysylki/{resource.WysylkaId}/xml"), "ksef.odczyt");
        yield return new ActionDefinition(
            new ResourceAction("ponow", "ksef.akcja.ponow", "POST", $"/api/v1/ksef/wysylki/{resource.WysylkaId}/ponow", Confirm: "ksef.akcja.ponow_potwierdz"), "ksef.wysylka",
            resource is { StatusWysylki: "Wstrzymana", Status: not "Zwolniona" } ? null : "ksef.akcja.offline_niewstrzymana");
        yield return new ActionDefinition(
            new ResourceAction("korekta_techniczna", "ksef.akcja.korekta_techniczna", "POST", $"{baza}/korekta-techniczna", Confirm: "ksef.akcja.korekta_techniczna_potwierdz"), "ksef.wysylka",
            resource.KorektaTechniczna ? null : "ksef.akcja.offline_nieodrzucona");
        yield return new ActionDefinition(
            new ResourceAction("doslij_ponownie", "ksef.akcja.doslij_ponownie", "POST", $"{baza}/doslij-ponownie", Confirm: "ksef.akcja.doslij_ponownie_potwierdz"), "ksef.wysylka",
            resource.PonowneDoslanie ? null : "ksef.akcja.offline_bez_uprawnien");
    }
}

internal sealed class FakturaOfflineActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        KsefOfflineSupport.TypFaktury, "KSeF — faktura offline", typeof(FakturaOfflineDto), f => ((FakturaOfflineDto)f).Id.ToString(),
        [
            new ActionDescriptor("wizualizacja", "Pobierz PDF z kodami QR", "faktury.odczyt"), new ActionDescriptor("xml", "Pobierz plik XML", "ksef.odczyt"),
            new ActionDescriptor("ponow", "Ponów", "ksef.wysylka"), new ActionDescriptor("korekta_techniczna", "Korekta techniczna", "ksef.wysylka"),
            new ActionDescriptor("doslij_ponownie", "Doślij ponownie", "ksef.wysylka"),
        ]);
}

internal sealed class StanOfflineActionProvider : IActionProvider<StanOfflineDto>
{
    public IEnumerable<ActionDefinition> GetActions(StanOfflineDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        const string baza = "/api/v1/ksef/offline";
        yield return new ActionDefinition(
            new ResourceAction("certyfikat", "ksef.akcja.certyfikat_offline", "PUT", $"{baza}/certyfikat"), "ksef.konfiguracja", resource.Srodowisko is null ? "ksef.akcja.brak_polaczenia" : null);
        yield return new ActionDefinition(
            new ResourceAction("usun_certyfikat", "ksef.akcja.usun_certyfikat", "DELETE", $"{baza}/certyfikat", Confirm: "ksef.akcja.usun_certyfikat_potwierdz"), "ksef.konfiguracja",
            resource.Certyfikat is null ? "ksef.akcja.brak_certyfikatu" : null);
        yield return new ActionDefinition(new ResourceAction("komunikat", "ksef.akcja.komunikat", "POST", $"{baza}/komunikaty"), "ksef.konfiguracja");
    }
}

internal sealed class StanOfflineActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        KsefOfflineSupport.TypStanu, "KSeF — ustawienia offline", typeof(StanOfflineDto), _ => "-",
        [
            new ActionDescriptor("certyfikat", "Certyfikat offline", "ksef.konfiguracja"), new ActionDescriptor("usun_certyfikat", "Usuń certyfikat", "ksef.konfiguracja"),
            new ActionDescriptor("komunikat", "Zapisz komunikat ministerstwa", "ksef.konfiguracja"),
        ]);
}

internal sealed class KomunikatKsefActionProvider : IActionProvider<KomunikatKsefDto>
{
    public IEnumerable<ActionDefinition> GetActions(KomunikatKsefDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var baza = $"/api/v1/ksef/offline/komunikaty/{resource.Id}";
        var blokada = resource.Uniewazniony ? "ksef.akcja.komunikat_uniewazniony" : null;
        yield return new ActionDefinition(new ResourceAction("zakoncz", "ksef.akcja.komunikat_zakoncz", "POST", $"{baza}/zakoncz"), "ksef.konfiguracja", blokada);
        yield return new ActionDefinition(
            new ResourceAction("uniewaznij", "ksef.akcja.komunikat_uniewaznij", "POST", $"{baza}/uniewaznij", Confirm: "ksef.akcja.komunikat_uniewaznij_potwierdz"), "ksef.konfiguracja", blokada);
    }
}

internal sealed class KomunikatKsefActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        KsefOfflineSupport.TypKomunikatu, "KSeF — komunikat o awarii", typeof(KomunikatKsefDto), k => ((KomunikatKsefDto)k).Id.ToString(),
        [new ActionDescriptor("zakoncz", "Zapisz koniec", "ksef.konfiguracja"), new ActionDescriptor("uniewaznij", "Unieważnij", "ksef.konfiguracja")]);
}
