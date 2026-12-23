using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Dokumenty.Wydruki;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

public static class WindykacjaUklady
{
    public const string Lista = "windykacja.lista";
    public const string Pismo = "windykacja.pismo";
}

internal sealed class PismoListMetadataProvider(IEnumerable<RodzajPisma> rodzaje) : IListMetadataProvider<PismoDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("numer", "rozrachunek.pole.numer", FieldTypes.Text, 10),
            new("rodzaj", "windykacja.pole.rodzaj", FieldTypes.Enum, 20, Options: Opcje(rodzaje)),
            new("dluznik.nazwa", "windykacja.pole.dluznik", FieldTypes.Text, 30),
            new("dataWystawienia", "windykacja.pole.data_wystawienia", FieldTypes.Date, 40, Sortable: true, SortKey: "dataWystawienia"),
            new("terminZaplaty", "windykacja.pole.termin_zaplaty", FieldTypes.Date, 50, Sortable: true, SortKey: "terminZaplaty"),
            new("razem", "windykacja.pole.razem", FieldTypes.Money, 60, Sortable: true, SortKey: "razem"),
            new("waluta", "rozrachunek.pole.waluta", FieldTypes.Text, 70),
            new("anulowane", "windykacja.pole.anulowane", FieldTypes.Boolean, 80),
        ],
        [
            new("rodzaj", "windykacja.pole.rodzaj", FieldTypes.Enum, Opcje(rodzaje)),
            new("anulowane", "windykacja.pole.anulowane", FieldTypes.Boolean),
            new("q", "windykacja.filtr.q", FieldTypes.Text),
        ],
        ["dataWystawienia", "terminZaplaty", "razem"]);

    public static IReadOnlyList<FieldOption> Opcje(IEnumerable<RodzajPisma> rodzaje) =>
        [.. rodzaje.OrderBy(r => r.Kolejnosc).Select(r => new FieldOption(r.Kod, $"windykacja.rodzaj.{r.Kod}"))];
}

/// <summary>Należności wybiera się na ekranie z listy zaległości, więc nie są polem formularza.</summary>
internal sealed class PismoFormularz(IEnumerable<RodzajPisma> rodzaje, IEnumerable<RodzajOdsetek> odsetki, TranslationCatalog jezyki) : IFieldMetadataProvider<PismoDane>
{
    private const string Sekcja = "windykacja.sekcja.dane";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PismoDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("windykacja.edycja");
        IReadOnlyList<FieldOption> stopy = [.. odsetki.OrderBy(o => o.Kolejnosc).Select(o => o.Kod).Append(RodzajOdsetek.Brak).Select(k => new FieldOption(k, $"windykacja.odsetki.{k}"))];
        return
        [
            new("rodzaj", FieldTypes.Enum, "windykacja.pole.rodzaj", 10, Sekcja, Required: true, Options: PismoListMetadataProvider.Opcje(rodzaje), Editable: e),
            new("terminZaplaty", FieldTypes.Date, "windykacja.pole.termin_zaplaty", 20, Sekcja, Editable: e),
            new("rodzajOdsetek", FieldTypes.Enum, "windykacja.pole.rodzaj_odsetek", 30, Sekcja, Options: stopy, Editable: e),
            new("rekompensata", FieldTypes.Boolean, "windykacja.pole.dolicz_rekompensate", 40, Sekcja, Editable: e),
            new("jezyk", FieldTypes.Enum, "wydruk.pole.jezyk", 50, Sekcja, Options: WydrukiMetadane.Jezyki(jezyki), Editable: e),
            new("tresc", FieldTypes.Textarea, "windykacja.pole.tresc", 60, Sekcja, MaxLength: PismoWindykacyjne.MaksymalnaDlugoscTresci, Editable: e),
        ];
    }
}

internal sealed class PismaListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<PismoDto>(katalog)
{
    public override string Klucz => WindykacjaUklady.Lista;

    public override string Nazwa => "Noty i wezwania — lista";

    public override string WymaganeUprawnienie => "rozrachunki.odczyt";
}

internal sealed class PismoUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<PismoDane>(katalog)
{
    public override string Klucz => WindykacjaUklady.Pismo;

    public override string Nazwa => "Nota lub wezwanie — formularz";

    public override string WymaganeUprawnienie => "rozrachunki.odczyt";
}

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyPism : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record MetadanePisma : IQuery<RozrachunkiMetadaneFormularza>, ITenantScoped;

internal sealed class WindykacjaMetadaneHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyPism, Result<ListMetadata>>, IRequestHandler<MetadanePisma, Result<RozrachunkiMetadaneFormularza>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyPism request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            WindykacjaUklady.Lista, catalog.List<PismoDto>(await RozrachunkiPola.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);

    public async Task<Result<RozrachunkiMetadaneFormularza>> Handle(MetadanePisma request, CancellationToken cancellationToken)
    {
        var context = await RozrachunkiPola.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false);
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(WindykacjaUklady.Pismo, catalog.Fields(new FormMetadataContext<PismoDane>(null, context)), cancellationToken).ConfigureAwait(false);
        return new RozrachunkiMetadaneFormularza(pola, uklad);
    }
}

internal sealed class PismoActionProvider : IActionProvider<PismoDto>
{
    public IEnumerable<ActionDefinition> GetActions(PismoDto p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var (baza, powod) = ($"/api/v1/windykacja/pisma/{p.Id}", p.Anulowane ? "windykacja.akcja.anulowane" : null);
        yield return new ActionDefinition(new ResourceAction("pdf", "windykacja.akcja.pdf", "GET", $"{baza}/pdf"), "rozrachunki.odczyt");
        yield return new ActionDefinition(new ResourceAction("wyslij_email", "windykacja.akcja.wyslij", "POST", $"{baza}/wyslij-email"), "windykacja.edycja", powod);
        yield return new ActionDefinition(new ResourceAction("anuluj", "windykacja.akcja.anuluj", "POST", $"{baza}/anuluj"), "windykacja.edycja", powod);
    }
}

internal sealed class PismoActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        WindykacjaSupport.TypZasobu, "Nota lub wezwanie", typeof(PismoDto), r => ((PismoDto)r).Id.ToString(),
        [
            new ActionDescriptor("pdf", "Pobierz PDF", "rozrachunki.odczyt"), new ActionDescriptor("wyslij_email", "Wyślij e-mailem", "windykacja.edycja"),
            new ActionDescriptor("anuluj", "Anuluj pismo", "windykacja.edycja"),
        ]);
}

internal sealed class WindykacjaPermissionProvider : IPermissionProvider
{
    public string Modul => "Rozrachunki";

    public IEnumerable<PermissionDefinition> Permissions => [new("windykacja", "edycja", "Wystawianie, wysyłanie i anulowanie not odsetkowych i wezwań do zapłaty")];
}

internal sealed class WindykacjaNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items => [new("windykacja", "Noty i wezwania", "/windykacja", "gavel", "rozrachunki.odczyt", 9, "Dokumenty")];
}
