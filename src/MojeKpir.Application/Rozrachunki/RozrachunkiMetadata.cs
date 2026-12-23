using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

/// <summary>Zasoby układów interfejsu rozrachunków (ADR-062).</summary>
public static class RozrachunkiUklady
{
    public const string Lista = "rozrachunki.lista";
    public const string Rozrachunek = "rozrachunki.rozrachunek";
    public const string Platnosci = "platnosci.lista";
    public const string Platnosc = "platnosci.platnosc";
}

internal static class RozrachunkiPola
{
    public static IReadOnlyList<FieldOption> Opcje<T>(string klucz)
        where T : struct, Enum => [.. Enum.GetNames<T>().Select(n => new FieldOption(n, $"{klucz}.{n}"))];

    public static IReadOnlyList<FieldOption> Formy(IEnumerable<FormaPlatnosci> formy, bool doWyboru) =>
        [.. formy.Where(f => !doWyboru || f.DoWyboru).OrderBy(f => f.Kolejnosc).Select(f => new FieldOption(f.Kod, $"platnosc.forma.{f.Kod}"))];

    public static async Task<ActionContext> KontekstAsync(ICurrentPermissions permissions, CancellationToken ct) =>
        new((await permissions.GetAsync(ct).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
}

internal sealed class RozrachunekListMetadataProvider : IListMetadataProvider<RozrachunekDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("numer", "rozrachunek.pole.numer", FieldTypes.Text, 10, Sortable: true, SortKey: "numer"),
            new("rodzaj", "rozrachunek.pole.rodzaj", FieldTypes.Enum, 20, Options: RozrachunkiPola.Opcje<RodzajRozrachunku>("rozrachunek.rodzaj")),
            new("kontrahent.nazwa", "rozrachunek.pole.kontrahent", FieldTypes.Text, 30),
            new("dataDokumentu", "rozrachunek.pole.data_dokumentu", FieldTypes.Date, 40, Sortable: true, SortKey: "dataDokumentu"),
            new("termin", "rozrachunek.pole.termin", FieldTypes.Date, 50, Sortable: true, SortKey: "termin"),
            new("dniPoTerminie", "rozrachunek.pole.dni_po_terminie", FieldTypes.WholeNumber, 55),
            new("kwota", "rozrachunek.pole.kwota", FieldTypes.Money, 60),
            new("rozliczono", "rozrachunek.pole.rozliczono", FieldTypes.Money, 70),
            new("saldo", "rozrachunek.pole.saldo", FieldTypes.Money, 80, Sortable: true, SortKey: "saldo"),
            new("waluta", "rozrachunek.pole.waluta", FieldTypes.Text, 85),
            new("status", "rozrachunek.pole.status", FieldTypes.Enum, 90, Options: RozrachunkiPola.Opcje<StatusRozrachunku>("rozrachunek.status")),
        ],
        [
            new("rodzaj", "rozrachunek.pole.rodzaj", FieldTypes.Enum, RozrachunkiPola.Opcje<RodzajRozrachunku>("rozrachunek.rodzaj")),
            new("otwarte", "rozrachunek.filtr.otwarte", FieldTypes.Boolean),
            new("przeterminowane", "rozrachunek.filtr.przeterminowane", FieldTypes.Boolean),
            new("q", "rozrachunek.filtr.q", FieldTypes.Text),
        ],
        ["termin", "dataDokumentu", "numer", "saldo"]);
}

internal sealed class PlatnoscListMetadataProvider(IEnumerable<FormaPlatnosci> formy) : IListMetadataProvider<PlatnoscDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("data", "platnosc.pole.data", FieldTypes.Date, 10, Sortable: true, SortKey: "data"),
            new("kierunek", "platnosc.pole.kierunek", FieldTypes.Enum, 20, Options: RozrachunkiPola.Opcje<KierunekPlatnosci>("platnosc.kierunek")),
            new("kontrahentNazwa", "rozrachunek.pole.kontrahent", FieldTypes.Text, 30),
            new("kwota", "rozrachunek.pole.kwota", FieldTypes.Money, 40, Sortable: true, SortKey: "kwota"),
            new("waluta", "rozrachunek.pole.waluta", FieldTypes.Text, 45),
            new("nierozliczono", "platnosc.pole.nierozliczono", FieldTypes.Money, 50),
            new("forma", "platnosc.pole.forma", FieldTypes.Enum, 60, Options: RozrachunkiPola.Formy(formy, doWyboru: false)),
            new("zrodlo", "platnosc.pole.zrodlo", FieldTypes.Enum, 70, Options: RozrachunkiPola.Opcje<ZrodloPlatnosci>("platnosc.zrodlo")),
            new("opis", "platnosc.pole.opis", FieldTypes.Text, 80),
            new("anulowana", "platnosc.pole.anulowana", FieldTypes.Boolean, 90),
        ],
        [
            new("kierunek", "platnosc.pole.kierunek", FieldTypes.Enum, RozrachunkiPola.Opcje<KierunekPlatnosci>("platnosc.kierunek")),
            new("nierozliczone", "platnosc.filtr.nierozliczone", FieldTypes.Boolean),
            new("dataOd", "rozrachunek.filtr.od", FieldTypes.Date),
            new("dataDo", "rozrachunek.filtr.do", FieldTypes.Date),
            new("q", "platnosc.filtr.q", FieldTypes.Text),
        ],
        ["data", "kwota"]);
}

internal sealed class RozrachunekFormularz : IFieldMetadataProvider<RozrachunekDane>
{
    private const string Sekcja = "rozrachunek.sekcja.dane";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<RozrachunekDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("platnosci.edycja");
        return
        [
            new("rodzaj", FieldTypes.Enum, "rozrachunek.pole.rodzaj", 10, Sekcja, Required: true, Options: RozrachunkiPola.Opcje<RodzajRozrachunku>("rozrachunek.rodzaj"), Editable: e),
            new("numer", FieldTypes.Text, "rozrachunek.pole.numer", 20, Sekcja, Required: true, MaxLength: Rozrachunek.MaksymalnaDlugoscNumeru, Editable: e),
            new("kontrahentId", FieldTypes.Lookup, "rozrachunek.pole.kontrahent", 30, Sekcja, LookupSource: ZakupFieldMetadataProvider.LookupKontrahent, Editable: e),
            new("kontrahentNazwa", FieldTypes.Text, "rozrachunek.pole.kontrahent_nazwa", 35, Sekcja, MaxLength: Rozrachunek.MaksymalnaDlugoscNazwy, Editable: e),
            new("dataDokumentu", FieldTypes.Date, "rozrachunek.pole.data_dokumentu", 40, Sekcja, Required: true, Editable: e),
            new("termin", FieldTypes.Date, "rozrachunek.pole.termin", 50, Sekcja, Editable: e),
            new("kwota", FieldTypes.Money, "rozrachunek.pole.kwota", 60, Sekcja, Required: true, Min: 0.01m, Max: Rozrachunek.MaksymalnaKwota, Editable: e),
            new("waluta", FieldTypes.Text, "rozrachunek.pole.waluta", 70, Sekcja, MaxLength: 3, Pattern: "^[A-Za-z]{3}$", Editable: e),
            new("uwagi", FieldTypes.Textarea, "rozrachunek.pole.uwagi", 80, Sekcja, MaxLength: Rozrachunek.MaksymalnaDlugoscUwag, Editable: e),
        ];
    }
}

internal sealed class PlatnoscFormularz(IEnumerable<FormaPlatnosci> formy) : IFieldMetadataProvider<PlatnoscDane>
{
    private const string Sekcja = "platnosc.sekcja.dane";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PlatnoscDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("platnosci.edycja");
        return
        [
            new("kierunek", FieldTypes.Enum, "platnosc.pole.kierunek", 10, Sekcja, Required: true, Options: RozrachunkiPola.Opcje<KierunekPlatnosci>("platnosc.kierunek"), Editable: e),
            new("data", FieldTypes.Date, "platnosc.pole.data", 20, Sekcja, Required: true, Editable: e),
            new("kwota", FieldTypes.Money, "rozrachunek.pole.kwota", 30, Sekcja, Required: true, Min: 0.01m, Max: Rozrachunek.MaksymalnaKwota, Editable: e),
            new("waluta", FieldTypes.Text, "rozrachunek.pole.waluta", 40, Sekcja, MaxLength: 3, Pattern: "^[A-Za-z]{3}$", Editable: e),
            new("kurs", FieldTypes.DecimalNumber, "platnosc.pole.kurs", 45, Sekcja, Min: 0.000001m, Max: Platnosc.MaksymalnyKurs, Editable: e, VisibleWhen: new FieldCondition("waluta", "ne", ["PLN"])),
            new("forma", FieldTypes.Enum, "platnosc.pole.forma", 50, Sekcja, Options: RozrachunkiPola.Formy(formy, doWyboru: true), Editable: e),
            new("kontrahentId", FieldTypes.Lookup, "rozrachunek.pole.kontrahent", 60, Sekcja, LookupSource: ZakupFieldMetadataProvider.LookupKontrahent, Editable: e),
            new("kontrahentNazwa", FieldTypes.Text, "rozrachunek.pole.kontrahent_nazwa", 65, Sekcja, MaxLength: Rozrachunek.MaksymalnaDlugoscNazwy, Editable: e),
            new("opis", FieldTypes.Text, "platnosc.pole.opis", 70, Sekcja, MaxLength: Platnosc.MaksymalnaDlugoscOpisu, Editable: e),
            new("automatycznie", FieldTypes.Boolean, "platnosc.pole.automatycznie", 80, Sekcja, Editable: e),
        ];
    }
}

internal sealed class RozrachunkiListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<RozrachunekDto>(katalog)
{
    public override string Klucz => RozrachunkiUklady.Lista;

    public override string Nazwa => "Rozrachunki — lista";

    public override string WymaganeUprawnienie => "rozrachunki.odczyt";
}

internal sealed class PlatnosciListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<PlatnoscDto>(katalog)
{
    public override string Klucz => RozrachunkiUklady.Platnosci;

    public override string Nazwa => "Płatności — lista";

    public override string WymaganeUprawnienie => "rozrachunki.odczyt";
}

internal sealed class RozrachunekUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<RozrachunekDane>(katalog)
{
    public override string Klucz => RozrachunkiUklady.Rozrachunek;

    public override string Nazwa => "Rozrachunek ręczny — formularz";

    public override string WymaganeUprawnienie => "rozrachunki.odczyt";
}

internal sealed class PlatnoscUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<PlatnoscDane>(katalog)
{
    public override string Klucz => RozrachunkiUklady.Platnosc;

    public override string Nazwa => "Płatność — formularz";

    public override string WymaganeUprawnienie => "rozrachunki.odczyt";
}

public sealed record RozrachunkiMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyRozrachunkow : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyPlatnosci : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record MetadaneRozrachunku : IQuery<RozrachunkiMetadaneFormularza>, ITenantScoped;

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record MetadanePlatnosci : IQuery<RozrachunkiMetadaneFormularza>, ITenantScoped;

internal sealed class RozrachunkiMetadaneHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyRozrachunkow, Result<ListMetadata>>, IRequestHandler<MetadaneListyPlatnosci, Result<ListMetadata>>,
        IRequestHandler<MetadaneRozrachunku, Result<RozrachunkiMetadaneFormularza>>, IRequestHandler<MetadanePlatnosci, Result<RozrachunkiMetadaneFormularza>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyRozrachunkow request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            RozrachunkiUklady.Lista, catalog.List<RozrachunekDto>(await RozrachunkiPola.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);

    public async Task<Result<ListMetadata>> Handle(MetadaneListyPlatnosci request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            RozrachunkiUklady.Platnosci, catalog.List<PlatnoscDto>(await RozrachunkiPola.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);

    public Task<Result<RozrachunkiMetadaneFormularza>> Handle(MetadaneRozrachunku request, CancellationToken cancellationToken) =>
        FormularzAsync<RozrachunekDane>(RozrachunkiUklady.Rozrachunek, cancellationToken);

    public Task<Result<RozrachunkiMetadaneFormularza>> Handle(MetadanePlatnosci request, CancellationToken cancellationToken) =>
        FormularzAsync<PlatnoscDane>(RozrachunkiUklady.Platnosc, cancellationToken);

    private async Task<Result<RozrachunkiMetadaneFormularza>> FormularzAsync<T>(string klucz, CancellationToken ct)
        where T : class
    {
        var context = await RozrachunkiPola.KontekstAsync(permissions, ct).ConfigureAwait(false);
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(klucz, catalog.Fields(new FormMetadataContext<T>(null, context)), ct).ConfigureAwait(false);
        return new RozrachunkiMetadaneFormularza(pola, uklad);
    }
}

internal sealed class RozrachunekActionProvider : IActionProvider<RozrachunekDto>
{
    public IEnumerable<ActionDefinition> GetActions(RozrachunekDto r)
    {
        ArgumentNullException.ThrowIfNull(r);
        yield return new ActionDefinition(
            new ResourceAction("zaplata", "rozrachunek.akcja.zaplata", "POST", "/api/v1/platnosci"), "platnosci.edycja", r.Saldo == 0m ? "rozrachunek.akcja.rozliczony" : null);
        yield return new ActionDefinition(
            new ResourceAction("kompensata", "rozrachunek.akcja.kompensata", "POST", "/api/v1/rozrachunki/kompensata"), "platnosci.edycja", r.Saldo <= 0m ? "rozrachunek.akcja.rozliczony" : null);
        if (r.Zrodlo == nameof(ZrodloRozrachunku.Reczny) && r.Status != nameof(StatusRozrachunku.Anulowany))
        {
            yield return new ActionDefinition(
                new ResourceAction("anuluj", "rozrachunek.akcja.anuluj", "POST", $"/api/v1/rozrachunki/{r.Id}/anuluj"), "platnosci.edycja",
                r.Rozliczono != 0m ? "rozrachunek.akcja.ma_zaplaty" : null);
        }
    }
}

internal sealed class RozrachunekActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        RozrachunkiSupport.TypZasobu, "Rozrachunek", typeof(RozrachunekDto), r => ((RozrachunekDto)r).Id.ToString(),
        [
            new ActionDescriptor("zaplata", "Zarejestruj płatność", "platnosci.edycja"), new ActionDescriptor("kompensata", "Potrąć", "platnosci.edycja"),
            new ActionDescriptor("anuluj", "Anuluj rozrachunek", "platnosci.edycja"),
        ]);
}

internal sealed class PlatnoscActionProvider : IActionProvider<PlatnoscDto>
{
    public IEnumerable<ActionDefinition> GetActions(PlatnoscDto p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var powod = p.Anulowana ? "platnosc.akcja.anulowana" : null;
        yield return new ActionDefinition(
            new ResourceAction("przypisz", "platnosc.akcja.przypisz", "POST", $"/api/v1/platnosci/{p.Id}/alokacje"), "platnosci.edycja",
            powod ?? (p.Nierozliczono == 0m ? "platnosc.akcja.rozliczona" : null));
        yield return new ActionDefinition(new ResourceAction("anuluj", "platnosc.akcja.anuluj", "POST", $"/api/v1/platnosci/{p.Id}/anuluj"), "platnosci.edycja", powod);
    }
}

internal sealed class PlatnoscActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        RozrachunkiSupport.TypPlatnosci, "Płatność", typeof(PlatnoscDto), r => ((PlatnoscDto)r).Id.ToString(),
        [new ActionDescriptor("przypisz", "Przypisz do rozrachunku", "platnosci.edycja"), new ActionDescriptor("anuluj", "Anuluj płatność", "platnosci.edycja")]);
}
