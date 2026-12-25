using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Domain.Ksef;

namespace MojeKpir.Application.Ksef;

/// <summary>Akcje pobierania faktur: ustawienia i zlecenie przebiegu.</summary>
internal sealed class ImportKsefActionProvider : IActionProvider<ImportKsefDto>
{
    public IEnumerable<ActionDefinition> GetActions(ImportKsefDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var zakup = resource.Zakres == nameof(ZakresImportuKsef.Zakup);
        var baza = zakup ? "/api/v1/ksef/zakupy/import" : "/api/v1/ksef/sprzedaz/import";
        var brak = resource.Srodowisko is null ? "ksef.akcja.brak_polaczenia" : null;
        yield return new ActionDefinition(
            new ResourceAction("uruchom", zakup ? "ksef.akcja.pobierz_faktury" : "ksef.akcja.pobierz_sprzedaz", "POST", $"{baza}/uruchom"), "ksef.import",
            brak ?? (!resource.Wlaczone ? "ksef.pobieranie_wylaczone" : !resource.Gotowe ? "ksef.srodowisko_niedozwolone" : resource.WToku ? "ksef.akcja.pobieranie_trwa" : null));
        yield return new ActionDefinition(new ResourceAction("ustaw", "ksef.akcja.ustaw_pobieranie", "PUT", baza), "ksef.import", brak);
    }
}

internal sealed class ImportKsefActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        KsefZakupySupport.TypImportu, "KSeF — pobieranie list faktur", typeof(ImportKsefDto), _ => "-",
        [new ActionDescriptor("uruchom", "Pobierz nowe faktury", "ksef.import"), new ActionDescriptor("ustaw", "Ustawienia pobierania", "ksef.import")]);
}

internal sealed class ZakupKsefActionProvider : IActionProvider<FakturaZakupuKsefDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaZakupuKsefDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var baza = $"/api/v1/ksef/zakupy/{resource.Id}";
        var plik = resource.StatusPliku == nameof(StatusPlikuZakupuKsef.Pobrany);
        var stan = resource.Status switch
        {
            nameof(StatusFakturyZakupuKsef.Zaimportowana) => "ksef.zakup_zaimportowany",
            nameof(StatusFakturyZakupuKsef.Pominieta) => "ksef.zakup_pominiety",
            _ => null,
        };
        yield return new ActionDefinition(
            new ResourceAction("importuj", resource.WprowadzonyDokumentId is null ? "ksef.akcja.zakup_importuj" : "ksef.akcja.zakup_powiaz", "POST", $"{baza}/importuj"), "ksef.import",
            stan ?? (plik || resource.WprowadzonyDokumentId is not null ? null : "ksef.zakup_bez_pliku"));
        yield return new ActionDefinition(new ResourceAction("pomin", "ksef.akcja.zakup_pomin", "POST", $"{baza}/pomin"), "ksef.import", stan);
        yield return new ActionDefinition(
            new ResourceAction("przywroc", "ksef.akcja.zakup_przywroc", "POST", $"{baza}/przywroc"), "ksef.import",
            resource.Status == nameof(StatusFakturyZakupuKsef.Pominieta) ? null : "ksef.zakup_nie_pominiety");
        yield return new ActionDefinition(
            new ResourceAction("pobierz_plik", "ksef.akcja.zakup_ponow_plik", "POST", $"{baza}/pobierz-plik"), "ksef.import",
            resource.StatusPliku == nameof(StatusPlikuZakupuKsef.Blad) ? null : "ksef.plik_nie_do_ponowienia");
        yield return new ActionDefinition(new ResourceAction("xml", "ksef.akcja.xml", "GET", $"{baza}/xml"), "ksef.odczyt", plik ? null : "ksef.zakup_bez_pliku");
    }
}

internal sealed class ZakupKsefActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        KsefZakupySupport.TypFaktury, "KSeF — faktura zakupu", typeof(FakturaZakupuKsefDto), f => ((FakturaZakupuKsefDto)f).Id.ToString(),
        [
            new ActionDescriptor("importuj", "Zaimportuj", "ksef.import"), new ActionDescriptor("pomin", "Pomiń", "ksef.import"), new ActionDescriptor("przywroc", "Przywróć", "ksef.import"),
            new ActionDescriptor("pobierz_plik", "Pobierz plik ponownie", "ksef.import"), new ActionDescriptor("xml", "Pobierz XML (KSeF)", "ksef.odczyt"),
        ]);
}
