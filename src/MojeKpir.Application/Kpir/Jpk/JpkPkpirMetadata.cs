using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Jpk;

/// <summary>Zasoby układów interfejsu JPK_PKPIR (ADR-062): lista plików i formularz generowania.</summary>
public static class JpkPkpirUklady
{
    public const string Lista = "kpir.jpk.lista";
    public const string Generowanie = "kpir.jpk.generowanie";
}

/// <summary>
/// Pola zlecenia JPK_PKPIR (<see cref="GenerujJpkPkpirDto"/>): cel złożenia, okres (rok albo daty dla JPK na żądanie), dane podatnika (pola zagnieżdżone
/// <c>podatnik.*</c>, opcjonalne — uzupełnia je profil firmy; znacznik metody kasowej zawsze z ewidencji, ADR-071) i wynagrodzenia w naturze.
/// Reguły okresu zgodne z <see cref="GenerujJpkPkpirDtoValidator"/>.
/// </summary>
internal sealed class GenerujJpkPkpirFormularzMetadataProvider : IFieldMetadataProvider<GenerujJpkPkpirDto>
{
    private const string Okres = "kpir.jpk.sekcja.okres";
    private const string Podatnik = "kpir.jpk.sekcja.podatnik";
    private const string Rozliczenie = "kpir.jpk.sekcja.rozliczenie";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<GenerujJpkPkpirDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("jpk.generuj");
        var naZadanie = new FieldCondition("celZlozenia", "eq", [CelZlozeniaJpk.NaZadanie.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        var roczny = new FieldCondition("celZlozenia", "ne", [CelZlozeniaJpk.NaZadanie.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        return
        [
            new("celZlozenia", FieldTypes.Enum, "kpir.jpk.pole.cel_zlozenia", 10, Okres, Required: true, Editable: e,
                Options: [new("1", "kpir.jpk.cel.1"), new("2", "kpir.jpk.cel.2"), new("0", "kpir.jpk.cel.0")]),
            new("rok", FieldTypes.DecimalNumber, "kpir.jpk.pole.rok", 20, Okres, Min: 2000m, Max: 2200m, Editable: e, RequiredWhen: roczny),
            new("dataOd", FieldTypes.Date, "kpir.jpk.pole.data_od", 30, Okres, Editable: e, VisibleWhen: naZadanie),
            new("dataDo", FieldTypes.Date, "kpir.jpk.pole.data_do", 40, Okres, Editable: e, VisibleWhen: naZadanie),
            new("podatnik.imiePierwsze", FieldTypes.Text, "kpir.jpk.pole.imie", 50, Podatnik, MaxLength: 30, Editable: e),
            new("podatnik.nazwisko", FieldTypes.Text, "kpir.jpk.pole.nazwisko", 60, Podatnik, MaxLength: 81, Editable: e),
            new("podatnik.dataUrodzenia", FieldTypes.Date, "kpir.jpk.pole.data_urodzenia", 70, Podatnik, Editable: e),
            new("podatnik.kodUrzedu", FieldTypes.Text, "kpir.jpk.pole.kod_urzedu", 80, Podatnik, MinLength: 4, MaxLength: 4, Pattern: "^[0-9]{4}$", Editable: e),
            new("wynagrodzeniaWNaturze", FieldTypes.Money, "kpir.jpk.pole.wynagrodzenia_w_naturze", 100, Rozliczenie, Min: 0m, Max: Domain.Kpir.WpisKpir.MaksymalnaKwota, Editable: e),
        ];
    }
}

/// <summary>Kolumny listy plików JPK (<c>GET /kpir/jpk?rodzaj=&amp;rok=</c>); filtry odpowiadają parametrom zapytania, kolejność — od najnowszych.</summary>
internal sealed class PlikiJpkListMetadataProvider : IListMetadataProvider<PlikJpkDto>
{
    private static readonly FieldOption[] Cele = [new("0", "kpir.jpk.cel.0"), new("1", "kpir.jpk.cel.1"), new("2", "kpir.jpk.cel.2")];

    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("rodzaj", "kpir.jpk.kolumna.rodzaj", FieldTypes.Text, 10),
            new("celZlozenia", "kpir.jpk.pole.cel_zlozenia", FieldTypes.Enum, 20, Options: Cele),
            new("dataOd", "kpir.jpk.pole.data_od", FieldTypes.Date, 30),
            new("dataDo", "kpir.jpk.pole.data_do", FieldTypes.Date, 40),
            new("status", "kpir.jpk.kolumna.status", FieldTypes.Enum, 50, Options:
            [
                new("Wygenerowany", "kpir.jpk.status.wygenerowany"), new("Zatwierdzony", "kpir.jpk.status.zatwierdzony"),
                new("Wyslany", "kpir.jpk.status.wyslany"), new("Zastapiony", "kpir.jpk.status.zastapiony"),
            ]),
            new("liczbaWierszy", "kpir.jpk.kolumna.liczba_wierszy", FieldTypes.DecimalNumber, 60),
            new("sumaPrzychodow", "kpir.jpk.kolumna.suma_przychodow", FieldTypes.Money, 70),
            new("wygenerowanoO", "kpir.jpk.kolumna.wygenerowano", FieldTypes.Date, 80, Format: "date-time"),
            new("dataWyslania", "kpir.jpk.kolumna.data_wyslania", FieldTypes.Date, 90),
            new("numerReferencyjny", "kpir.jpk.kolumna.numer_referencyjny", FieldTypes.Text, 100),
        ],
        [
            new("rok", "kpir.filtr.rok", FieldTypes.DecimalNumber),
            new("rodzaj", "kpir.jpk.kolumna.rodzaj", FieldTypes.Text),
        ],
        []);
}

internal sealed class GenerujJpkPkpirFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<GenerujJpkPkpirDto>(katalog)
{
    public override string Klucz => JpkPkpirUklady.Generowanie;

    public override string Nazwa => "JPK_PKPIR — generowanie";

    public override string WymaganeUprawnienie => "jpk.odczyt";
}

internal sealed class PlikiJpkListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<PlikJpkDto>(katalog)
{
    public override string Klucz => JpkPkpirUklady.Lista;

    public override string Nazwa => "JPK — lista plików";

    public override string WymaganeUprawnienie => "jpk.odczyt";
}

/// <summary>Metadane formularza generowania; <c>DanePodatnikaZProfilu</c> — profil firmy ma komplet danych podatnika, pola <c>podatnik.*</c> są pominięte.</summary>
public sealed record JpkPkpirMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad, bool DanePodatnikaZProfilu = false);

[RequiresPermission("jpk.odczyt")]
[AllowApiKey]
public sealed record MetadaneGenerowaniaJpkPkpir : IQuery<JpkPkpirMetadaneFormularza>, ITenantScoped;

[RequiresPermission("jpk.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyPlikowJpk : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneGenerowaniaJpkPkpirHandler(
    FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady, Firmy.IDanePodatnikaQueries profil)
    : IRequestHandler<MetadaneGenerowaniaJpkPkpir, Result<JpkPkpirMetadaneFormularza>>
{
    public async Task<Result<JpkPkpirMetadaneFormularza>> Handle(MetadaneGenerowaniaJpkPkpir request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var zProfilu = await profil.KompletneAsync(cancellationToken).ConfigureAwait(false);
        var wszystkie = katalog.Fields(new FormMetadataContext<GenerujJpkPkpirDto>(null, context));
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            JpkPkpirUklady.Generowanie, zProfilu ? [.. wszystkie.Where(f => !f.Name.StartsWith("podatnik.", StringComparison.Ordinal))] : wszystkie, cancellationToken)
            .ConfigureAwait(false);
        return new JpkPkpirMetadaneFormularza(pola, uklad, zProfilu);
    }
}

internal sealed class MetadaneListyPlikowJpkHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyPlikowJpk, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyPlikowJpk request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return await uklady.ZastosujListeAsync(
            JpkPkpirUklady.Lista, katalog.List<PlikJpkDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>())), cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Akcje pliku JPK: pobranie i walidacja zawsze; zatwierdzenie świeżo wygenerowanego; oznaczenie wysłania zatwierdzonego.</summary>
internal sealed class PlikJpkActionProvider : IActionProvider<PlikJpkDto>
{
    public IEnumerable<ActionDefinition> GetActions(PlikJpkDto p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var baza = $"/api/v1/kpir/jpk/{p.Id}";
        yield return new ActionDefinition(new ResourceAction("pobierz", "kpir.jpk.akcja.pobierz", "GET", $"{baza}/plik"), "jpk.odczyt");
        yield return new ActionDefinition(new ResourceAction("waliduj", "kpir.jpk.akcja.waliduj", "GET", $"{baza}/walidacja"), "jpk.odczyt");
        if (p.Status == nameof(StatusPlikuJpk.Wygenerowany))
        {
            yield return new ActionDefinition(new ResourceAction("zatwierdz", "kpir.jpk.akcja.zatwierdz", "POST", $"{baza}/zatwierdz"), "jpk.zatwierdz");
        }
        else if (p.Status == nameof(StatusPlikuJpk.Zatwierdzony))
        {
            yield return new ActionDefinition(new ResourceAction("oznacz-wyslany", "kpir.jpk.akcja.oznacz_wyslany", "POST", $"{baza}/oznacz-wyslany"), "jpk.zatwierdz");
        }
    }
}

internal sealed class PlikJpkActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        JpkSupport.TypZasobu, "Plik JPK", typeof(PlikJpkDto), r => ((PlikJpkDto)r).Id.ToString(),
        [
            new ActionDescriptor("pobierz", "Pobierz", "jpk.odczyt"),
            new ActionDescriptor("waliduj", "Waliduj", "jpk.odczyt"),
            new ActionDescriptor("zatwierdz", "Zatwierdź", "jpk.zatwierdz"),
            new ActionDescriptor("oznacz-wyslany", "Oznacz jako wysłany", "jpk.zatwierdz"),
        ]);
}
