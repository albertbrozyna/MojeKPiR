using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Firmy;

/// <summary>Pola profilu firmy dla dynamicznego formularza (ograniczenia zgodne z <see cref="Firma"/> i walidatorem komendy).</summary>
internal sealed class FirmaFieldMetadataProvider : IFieldMetadataProvider<FirmaProfilDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<FirmaProfilDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var edytowalne = context.Permissions.Has("firma.edycja");

        FieldMetadata F(string name, string type, string label, int order, string section, bool required = false, int? maxLength = null, string? pattern = null) =>
            new(name, type, label, order, section, required, null, maxLength, null, null, pattern, null, null, true, edytowalne);

        yield return F("nazwaPelna", FieldTypes.Text, "Nazwa pełna", 10, "Dane firmy", required: true, maxLength: Firma.MaksymalnaDlugoscNazwy);
        yield return F("nazwaSkrocona", FieldTypes.Text, "Nazwa skrócona", 20, "Dane firmy", maxLength: Firma.MaksymalnaDlugoscNazwy);
        yield return F("nip", FieldTypes.Nip, "NIP", 30, "Dane firmy", maxLength: 13);
        yield return F("regon", FieldTypes.Text, "REGON", 40, "Dane firmy", maxLength: 14);
        yield return F("dataRozpoczeciaDzialalnosci", FieldTypes.Date, "Data rozpoczęcia działalności", 50, "Dane firmy");
        yield return F("dataRozpoczeciaEwidencji", FieldTypes.Date, "Data rozpoczęcia ewidencji w systemie", 60, "Dane firmy");
        yield return F("adresSiedziby.ulica", FieldTypes.Text, "Ulica", 70, "Adres siedziby", maxLength: 120);
        yield return F("adresSiedziby.nrBudynku", FieldTypes.Text, "Numer budynku", 80, "Adres siedziby", maxLength: 20);
        yield return F("adresSiedziby.nrLokalu", FieldTypes.Text, "Numer lokalu", 90, "Adres siedziby", maxLength: 20);
        yield return F("adresSiedziby.kodPocztowy", FieldTypes.Text, "Kod pocztowy", 100, "Adres siedziby", maxLength: 12, pattern: @"^\d{2}-\d{3}$");
        yield return F("adresSiedziby.miejscowosc", FieldTypes.Text, "Miejscowość", 110, "Adres siedziby", maxLength: 120);
        yield return F("adresSiedziby.kraj", FieldTypes.Text, "Kraj (ISO)", 120, "Adres siedziby", maxLength: 2);
        yield return F("email", FieldTypes.Text, "E-mail", 130, "Kontakt", maxLength: 254);
        yield return F("telefon", FieldTypes.Text, "Telefon", 140, "Kontakt", maxLength: 32);
    }
}

public sealed record MetadaneFormularzaFirmy(IReadOnlyList<FieldMetadata> Pola, UkladyUI.UkladZastosowanyDto? Uklad = null);

[RequiresPermission("firma.odczyt")]
public sealed record MetadaneFormularzaFirmyZapytanie : IQuery<MetadaneFormularzaFirmy>, ITenantScoped;

internal sealed class MetadaneFormularzaFirmyHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, UkladyUI.IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneFormularzaFirmyZapytanie, Result<MetadaneFormularzaFirmy>>
{
    public async Task<Result<MetadaneFormularzaFirmy>> Handle(MetadaneFormularzaFirmyZapytanie request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(FirmaUklady.Formularz, catalog.Fields(new FormMetadataContext<FirmaProfilDto>(null, context)), cancellationToken).ConfigureAwait(false);
        return new MetadaneFormularzaFirmy(pola, uklad);
    }
}

/// <summary>Słownik dozwolonych wartości ustawień podatkowych (UI nie zawiera własnych list wartości).</summary>
[RequiresPermission("firma.odczyt")]
public sealed record SlownikUstawien : IQuery<IReadOnlyDictionary<string, IReadOnlyList<string>>>, ITenantScoped;

internal sealed class SlownikUstawienHandler(IEnumerable<IWartosciUstawienia> wartosci, Identity.Abstractions.IBusinessCalendar kalendarz) : IRequestHandler<SlownikUstawien, Result<IReadOnlyDictionary<string, IReadOnlyList<string>>>>
{
    public async Task<Result<IReadOnlyDictionary<string, IReadOnlyList<string>>>> Handle(SlownikUstawien request, CancellationToken cancellationToken)
    {
        var wynik = Enum.GetValues<RodzajUstawienia>().ToDictionary(r => r.ToString(), r => UstawieniaWartosci.Dozwolone(r));
        foreach (var w in wartosci)
        {
            wynik[w.Rodzaj.ToString()] = await w.DozwoloneAsync(kalendarz.Today(), cancellationToken).ConfigureAwait(false);
        }

        return wynik;
    }
}

internal sealed class FirmaNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("firma", "Firma", "/firma", "business", "firma.odczyt", 31, "Dane"),
    ];
}
