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
            RodzajKontrahenta.Firma => "Firma",
            RodzajKontrahenta.OsobaFizycznaNieprowadzacaDzialalnosci => "Osoba fizyczna (bez działalności)",
            RodzajKontrahenta.PodmiotZagraniczny => "Podmiot zagraniczny",
            _ => "Jednostka publiczna",
        })).ToList();
        var identyfikatory = new FieldOption[]
        {
            new("Brak", "Brak"), new("Nip", "NIP"), new("NumerVatUe", "Numer VAT UE"), new("Zagraniczny", "Identyfikator zagraniczny"),
        };

        FieldMetadata F(
            string name, string type, string label, int order, string section, bool required = false, int? maxLength = null, decimal? min = null, decimal? max = null,
            string? pattern = null, IReadOnlyList<FieldOption>? options = null, FieldCondition? visibleWhen = null, FieldCondition? requiredWhen = null) =>
            new(name, type, label, order, section, required, null, maxLength, min, max, pattern, options, null, true, edytowalne, visibleWhen, requiredWhen);

        yield return F("rodzaj", FieldTypes.Enum, "Rodzaj kontrahenta", 10, "Dane podstawowe", required: true, options: rodzaje);
        yield return F("nazwa", FieldTypes.Text, "Nazwa", 20, "Dane podstawowe", required: true, maxLength: Kontrahent.MaksymalnaDlugoscNazwy);
        yield return F("rodzajIdentyfikatora", FieldTypes.Enum, "Rodzaj identyfikatora", 30, "Identyfikator", required: true, options: identyfikatory);
        yield return F("identyfikator", FieldTypes.Text, "Identyfikator", 40, "Identyfikator", maxLength: 40, visibleWhen: IdentyfikatorWymagany, requiredWhen: IdentyfikatorWymagany);
        yield return F("krajIdentyfikatora", FieldTypes.Text, "Kraj identyfikatora (ISO)", 50, "Identyfikator", maxLength: 2,
            visibleWhen: new("rodzajIdentyfikatora", "eq", ["Zagraniczny"]), requiredWhen: new("rodzajIdentyfikatora", "eq", ["Zagraniczny"]));
        yield return F("kraj", FieldTypes.Text, "Kraj (ISO)", 60, "Adres", required: true, maxLength: 2);
        yield return F("adres.ulica", FieldTypes.Text, "Ulica", 70, "Adres", maxLength: 120);
        yield return F("adres.nrBudynku", FieldTypes.Text, "Numer budynku", 80, "Adres", maxLength: 20);
        yield return F("adres.nrLokalu", FieldTypes.Text, "Numer lokalu", 90, "Adres", maxLength: 20);
        yield return F("adres.kodPocztowy", FieldTypes.Text, "Kod pocztowy", 100, "Adres", maxLength: 12, pattern: @"^\d{2}-\d{3}$");
        yield return F("adres.miejscowosc", FieldTypes.Text, "Miejscowość", 110, "Adres", maxLength: 120);
        yield return F("email", FieldTypes.Text, "E-mail", 120, "Kontakt", maxLength: 254);
        yield return F("telefon", FieldTypes.Text, "Telefon", 130, "Kontakt", maxLength: 32);
        yield return F("dostawca", FieldTypes.Boolean, "Dostawca", 140, "Oznaczenia");
        yield return F("odbiorca", FieldTypes.Boolean, "Odbiorca", 150, "Oznaczenia");
        yield return F("domyslnyTerminPlatnosciDni", FieldTypes.DecimalNumber, "Domyślny termin płatności (dni)", 160, "Płatności", min: 0, max: Kontrahent.MaksymalnyTermin);
        yield return F("notatki", FieldTypes.Textarea, "Notatki", 170, "Notatki", maxLength: 2000);
    }
}

internal sealed class KontrahentListMetadataProvider : IListMetadataProvider<KontrahentDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("nazwa", "Nazwa", FieldTypes.Text, 10, Sortable: true, SortKey: "nazwa"),
            new("identyfikator", "Identyfikator", FieldTypes.Text, 20),
            new("kraj", "Kraj", FieldTypes.Text, 30),
            new("dostawca", "Dostawca", FieldTypes.Boolean, 40),
            new("odbiorca", "Odbiorca", FieldTypes.Boolean, 50),
            new("utworzonoO", "Utworzono", FieldTypes.Date, 60, Sortable: true, SortKey: "utworzono", Format: "date-time"),
        ],
        [
            new("q", "Szukaj (nazwa, NIP)", FieldTypes.Text),
            new("oznaczenie", "Oznaczenie", FieldTypes.Enum, [new("dostawca", "Dostawca"), new("odbiorca", "Odbiorca")]),
            new("kraj", "Kraj (ISO)", FieldTypes.Text),
            new("zarchiwizowani", "Zarchiwizowani", FieldTypes.Boolean),
        ],
        ["nazwa", "utworzono"]);
}

public sealed record KontrahentMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladyUI.UkladZastosowanyDto? Uklad = null);

