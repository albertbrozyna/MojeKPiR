using MojeKpir.Extensions.Ui;

namespace MojeKpir.Plugin.Notatki;

/// <summary>
/// Ekrany dodatku zadeklarowane danymi (kontrakt 1.1, ADR-069): SPA renderuje je ogólną trasą /dodatki/{dodatek}/{ekran}, edytor układu działa
/// automatycznie, a pozycja menu pojawia się użytkownikom z uprawnieniem ekranu. Etykiety to klucze z Tlumaczenia/notatki.*.json.
/// </summary>
public sealed class NotatkiEkrany : IAddonScreenProvider
{
    private static readonly AddonFieldOption[] Priorytety =
    [
        new("niski", "notatki.priorytet.niski"),
        new("normalny", "notatki.priorytet.normalny"),
        new("wysoki", "notatki.priorytet.wysoki"),
    ];

    public IEnumerable<AddonScreen> Screens =>
    [
        new(
            Id: "lista",
            Kind: AddonScreenKinds.List,
            Title: "notatki.tytul_listy",
            Permission: "notatki.odczyt",
            DataEndpoint: "notatki",
            Fields:
            [
                new("tytul", AddonFieldTypes.Text, "notatki.pole.tytul", 10),
                new("priorytet", AddonFieldTypes.Text, "notatki.pole.priorytet", 20),
                new("termin", AddonFieldTypes.Date, "notatki.pole.termin", 30),
                new("wazna", AddonFieldTypes.Boolean, "notatki.pole.wazna", 40),
            ],
            FormScreen: "formularz",
            Menu: new AddonMenuItem("Dodatki", 10, "sticky_note_2")),
        new(
            Id: "formularz",
            Kind: AddonScreenKinds.Form,
            Title: "notatki.tytul_formularza",
            Permission: "notatki.odczyt",
            WritePermission: "notatki.edytuj",
            DataEndpoint: "notatki",
            Fields:
            [
                new("tytul", AddonFieldTypes.Text, "notatki.pole.tytul", 10, Required: true, MaxLength: NotatkiLimity.Tytul),
                new("tresc", AddonFieldTypes.Textarea, "notatki.pole.tresc", 20, MaxLength: NotatkiLimity.Tresc),
                new("priorytet", AddonFieldTypes.Enum, "notatki.pole.priorytet", 30, Required: true, Options: Priorytety),
                new("termin", AddonFieldTypes.Date, "notatki.pole.termin", 40),
                new("wazna", AddonFieldTypes.Boolean, "notatki.pole.wazna", 50),
            ],
            ListScreen: "lista"),
    ];
}
