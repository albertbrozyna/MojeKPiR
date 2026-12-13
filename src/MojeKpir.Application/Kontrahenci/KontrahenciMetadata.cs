using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.Kontrahenci;

namespace MojeKpir.Application.Kontrahenci;

/// <summary>Pola formularza kontrahenta. Ograniczenia (wymagalność, długości) muszą być zgodne z <see cref="KontrahentDaneValidator"/> — pilnuje tego test spójności.</summary>
internal sealed class KontrahentFieldMetadataProvider : IFieldMetadataProvider<KontrahentDto>
{
    private static readonly FieldCondition IdentyfikatorWymagany = new("rodzajIdentyfikatora", "ne", ["brak"]);

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<KontrahentDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var edytowalne = context.Permissions.Has("kontrahenci.edycja") && context.Resource is not { Zarchiwizowany: true };
        var rodzaje = Enum.GetValues<RodzajKontrahenta>().Select(r => new FieldOption(r.ToString(), r switch
        {
            RodzajKontrahenta.Firma => "ui.kontrahent.rodzaj.firma",
            RodzajKontrahenta.OsobaFizycznaNieprowadzacaDzialalnosci => "ui.kontrahent.rodzaj.osoba",
            RodzajKontrahenta.PodmiotZagraniczny => "ui.kontrahent.rodzaj.zagraniczny",
            _ => "ui.kontrahent.rodzaj.publiczna",
        })).ToList();
        var identyfikatory = new FieldOption[]
        {
            new("Brak", "ui.kontrahent.identyfikator.brak"), new("Nip", "ui.kontrahent.identyfikator.nip"), new("NumerVatUe", "ui.kontrahent.identyfikator.vat_ue"), new("Zagraniczny", "ui.kontrahent.identyfikator.zagraniczny"),
        };

        FieldMetadata F(
            string name, string type, string label, int order, string section, bool required = false, int? maxLength = null, decimal? min = null, decimal? max = null,
            string? pattern = null, IReadOnlyList<FieldOption>? options = null, FieldCondition? visibleWhen = null, FieldCondition? requiredWhen = null) =>
            new(name, type, label, order, section, required, null, maxLength, min, max, pattern, options, null, true, edytowalne, visibleWhen, requiredWhen);

        yield return F("rodzaj", FieldTypes.Enum, "ui.kontrahent.pole.rodzaj", 10, "ui.kontrahent.sekcja.dane_podstawowe", required: true, options: rodzaje);
        yield return F("nazwa", FieldTypes.Text, "ui.kontrahent.pole.nazwa", 20, "ui.kontrahent.sekcja.dane_podstawowe", required: true, maxLength: Kontrahent.MaksymalnaDlugoscNazwy);
        yield return F("rodzajIdentyfikatora", FieldTypes.Enum, "ui.kontrahent.pole.rodzaj_identyfikatora", 30, "ui.kontrahent.sekcja.identyfikator", required: true, options: identyfikatory);
        yield return F("identyfikator", FieldTypes.Text, "ui.kontrahent.pole.identyfikator", 40, "ui.kontrahent.sekcja.identyfikator", maxLength: 40, visibleWhen: IdentyfikatorWymagany, requiredWhen: IdentyfikatorWymagany);
        yield return F("krajIdentyfikatora", FieldTypes.Text, "ui.kontrahent.pole.kraj_identyfikatora", 50, "ui.kontrahent.sekcja.identyfikator", maxLength: 2,
            visibleWhen: new("rodzajIdentyfikatora", "eq", ["Zagraniczny"]), requiredWhen: new("rodzajIdentyfikatora", "eq", ["Zagraniczny"]));
        yield return F("kraj", FieldTypes.Text, "ui.kontrahent.pole.kraj", 60, "ui.kontrahent.sekcja.adres", required: true, maxLength: 2);
        yield return F("adres.ulica", FieldTypes.Text, "ui.kontrahent.pole.ulica", 70, "ui.kontrahent.sekcja.adres", maxLength: 120);
        yield return F("adres.nrBudynku", FieldTypes.Text, "ui.kontrahent.pole.nr_budynku", 80, "ui.kontrahent.sekcja.adres", maxLength: 20);
        yield return F("adres.nrLokalu", FieldTypes.Text, "ui.kontrahent.pole.nr_lokalu", 90, "ui.kontrahent.sekcja.adres", maxLength: 20);
        yield return F("adres.kodPocztowy", FieldTypes.Text, "ui.kontrahent.pole.kod_pocztowy", 100, "ui.kontrahent.sekcja.adres", maxLength: 12, pattern: @"^\d{2}-\d{3}$");
        yield return F("adres.miejscowosc", FieldTypes.Text, "ui.kontrahent.pole.miejscowosc", 110, "ui.kontrahent.sekcja.adres", maxLength: 120);
        yield return F("email", FieldTypes.Text, "ui.kontrahent.pole.email", 120, "ui.kontrahent.sekcja.kontakt", maxLength: 254);
        yield return F("telefon", FieldTypes.Text, "ui.kontrahent.pole.telefon", 130, "ui.kontrahent.sekcja.kontakt", maxLength: 32);
        yield return F("dostawca", FieldTypes.Boolean, "ui.kontrahent.pole.dostawca", 140, "ui.kontrahent.sekcja.oznaczenia");
        yield return F("odbiorca", FieldTypes.Boolean, "ui.kontrahent.pole.odbiorca", 150, "ui.kontrahent.sekcja.oznaczenia");
        yield return F("domyslnyTerminPlatnosciDni", FieldTypes.DecimalNumber, "ui.kontrahent.pole.termin_platnosci", 160, "ui.kontrahent.sekcja.platnosci", min: 0, max: Kontrahent.MaksymalnyTermin);
        yield return F("notatki", FieldTypes.Textarea, "ui.kontrahent.pole.notatki", 170, "ui.kontrahent.sekcja.notatki", maxLength: 2000);
    }
}

internal sealed class KontrahentListMetadataProvider : IListMetadataProvider<KontrahentDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("nazwa", "ui.kontrahent.pole.nazwa", FieldTypes.Text, 10, Sortable: true, SortKey: "nazwa"),
            new("identyfikator", "ui.kontrahent.pole.identyfikator", FieldTypes.Text, 20),
            new("kraj", "ui.kontrahent.pole.kraj", FieldTypes.Text, 30),
            new("dostawca", "ui.kontrahent.pole.dostawca", FieldTypes.Boolean, 40),
            new("odbiorca", "ui.kontrahent.pole.odbiorca", FieldTypes.Boolean, 50),
            new("utworzonoO", "ui.kontrahent.kolumna.utworzono", FieldTypes.Date, 60, Sortable: true, SortKey: "utworzono", Format: "date-time"),
        ],
        [
            new("q", "ui.kontrahent.filtr.q", FieldTypes.Text),
            new("oznaczenie", "ui.kontrahent.filtr.oznaczenie", FieldTypes.Enum, [new("dostawca", "ui.kontrahent.pole.dostawca"), new("odbiorca", "ui.kontrahent.pole.odbiorca")]),
            new("kraj", "ui.kontrahent.pole.kraj", FieldTypes.Text),
            new("zarchiwizowani", "ui.kontrahent.filtr.zarchiwizowani", FieldTypes.Boolean),
        ],
        ["nazwa", "utworzono"]);
}

public sealed record KontrahentMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladyUI.UkladZastosowanyDto? Uklad = null);

