using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Pit;

/// <summary>Zasoby układów interfejsu PIT (ADR-062).</summary>
public static class PitUklady
{
    public const string Zaliczki = "pit.zaliczki.lista";
    public const string Zaliczka = "pit.zaliczka";
    public const string Odliczenia = "pit.odliczenia.lista";
    public const string Odliczenie = "pit.odliczenie";
    public const string Straty = "pit.straty.lista";
    public const string Wplaty = "pit.wplaty.lista";
    public const string Wplata = "pit.wplata";
}

internal sealed class ZaliczkiPitListMetadataProvider : IListMetadataProvider<ZaliczkaPitDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("okres", "pit.pole.okres", FieldTypes.Text, 10),
            new("status", "pit.pole.status", FieldTypes.Enum, 20, Options: [.. StatusyZaliczekPit.Wszystkie.Select(s => new FieldOption(s, $"pit.status.{s}"))]),
            new("dochod", "pit.pole.dochod", FieldTypes.Money, 30),
            new("podstawa", "pit.pole.podstawa", FieldTypes.Money, 40),
            new("podatek", "pit.pole.podatek_od_poczatku", FieldTypes.Money, 50),
            new("zaliczka", "pit.pole.zaliczka", FieldTypes.Money, 60),
            new("zaplacono", "pit.pole.zaplacono", FieldTypes.Money, 70),
            new("doZaplaty", "pit.pole.do_zaplaty", FieldTypes.Money, 80),
            new("termin", "pit.pole.termin", FieldTypes.Date, 90),
        ],
        [new("rok", "pit.filtr.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class OdliczeniaPitListMetadataProvider(IEnumerable<IRodzajOdliczeniaPit> rodzaje) : IListMetadataProvider<OdliczeniePitDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("rok", "pit.pole.rok", FieldTypes.DecimalNumber, 10),
            new("rodzaj", "pit.pole.rodzaj", FieldTypes.Enum, 20, Options: [.. rodzaje.Select(r => new FieldOption(r.Kod, $"pit.rodzaj.{r.Kod}"))]),
            new("kwota", "pit.pole.kwota", FieldTypes.Money, 30),
            new("odMiesiaca", "pit.pole.od_miesiaca", FieldTypes.DecimalNumber, 40),
            new("rokStraty", "pit.pole.rok_straty", FieldTypes.DecimalNumber, 50),
            new("opis", "pit.pole.opis", FieldTypes.Text, 60),
        ],
        [new("rok", "pit.filtr.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class StratyPitListMetadataProvider : IListMetadataProvider<StrataPitDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("rok", "pit.pole.rok_straty", FieldTypes.DecimalNumber, 10),
            new("kwota", "pit.pole.kwota_straty", FieldTypes.Money, 20),
            new("odliczono", "pit.pole.odliczono", FieldTypes.Money, 30),
            new("pozostalo", "pit.pole.pozostalo", FieldTypes.Money, 40),
            new("limitWRoku", "pit.pole.limit_w_roku", FieldTypes.Money, 50),
            new("ostatniRok", "pit.pole.ostatni_rok", FieldTypes.DecimalNumber, 60),
        ],
        [],
        []);
}

internal sealed class WplatyPitListMetadataProvider : IListMetadataProvider<WplataPitDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("data", "pit.pole.data", FieldTypes.Date, 10),
            new("okres", "pit.pole.okres", FieldTypes.Text, 20),
            new("kwota", "pit.pole.kwota", FieldTypes.Money, 30),
            new("opis", "pit.pole.opis", FieldTypes.Text, 40),
        ],
        [new("rok", "pit.filtr.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class ZaliczkaPitFormularz : IFieldMetadataProvider<ZaliczkaPitDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ZaliczkaPitDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return
        [
            new("przychod", FieldTypes.Money, "pit.pole.przychod", 10, "pit.sekcja.dochod", Editable: false),
            new("koszty", FieldTypes.Money, "pit.pole.koszty", 20, "pit.sekcja.dochod", Editable: false),
            new("dochod", FieldTypes.Money, "pit.pole.dochod", 30, "pit.sekcja.dochod", Editable: false),
            new("straty", FieldTypes.Money, "pit.pole.straty", 40, "pit.sekcja.odliczenia", Editable: false),
            new("skladkiSpoleczne", FieldTypes.Money, "pit.pole.skladki_spoleczne", 50, "pit.sekcja.odliczenia", Editable: false),
            new("skladkaZdrowotna", FieldTypes.Money, "pit.pole.skladka_zdrowotna", 60, "pit.sekcja.odliczenia", Editable: false),
            new("odliczeniaOdDochodu", FieldTypes.Money, "pit.pole.odliczenia_od_dochodu", 70, "pit.sekcja.odliczenia", Editable: false),
            new("podstawa", FieldTypes.Money, "pit.pole.podstawa", 80, "pit.sekcja.podatek", Editable: false),
            new("podatek", FieldTypes.Money, "pit.pole.podatek_od_poczatku", 90, "pit.sekcja.podatek", Editable: false),
            new("poprzednie", FieldTypes.Money, "pit.pole.poprzednie", 100, "pit.sekcja.podatek", Editable: false),
            new("zaliczka", FieldTypes.Money, "pit.pole.zaliczka", 110, "pit.sekcja.podatek", Editable: false),
            new("termin", FieldTypes.Date, "pit.pole.termin", 120, "pit.sekcja.podatek", Editable: false),
            new("zaplacono", FieldTypes.Money, "pit.pole.zaplacono", 130, "pit.sekcja.podatek", Editable: false),
            new("doZaplaty", FieldTypes.Money, "pit.pole.do_zaplaty", 140, "pit.sekcja.podatek", Editable: false),
            new("uzasadnienie", FieldTypes.Text, "pit.pole.uzasadnienie", 150, "pit.sekcja.podatek", MaxLength: ZaliczkaPit.MaksymalnaDlugoscUzasadnienia, Editable: context.Permissions.Has("pit.zatwierdz")),
        ];
    }
}

internal sealed class OdliczeniePitFormularz(IEnumerable<IRodzajOdliczeniaPit> rodzaje) : IFieldMetadataProvider<OdliczeniePitDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<OdliczeniePitDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("pit.edycja");
        return
        [
            new("rok", FieldTypes.DecimalNumber, "pit.pole.rok", 10, "pit.sekcja.odliczenie", Required: true, Min: 2000m, Max: 2200m, Editable: e),
            new("rodzaj", FieldTypes.Enum, "pit.pole.rodzaj", 20, "pit.sekcja.odliczenie", Required: true, Options: [.. rodzaje.Select(r => new FieldOption(r.Kod, $"pit.rodzaj.{r.Kod}"))], Editable: e),
            new("kwota", FieldTypes.Money, "pit.pole.kwota", 30, "pit.sekcja.odliczenie", Required: true, Min: 0.01m, Max: WplataPit.MaksymalnaKwota, Editable: e),
            new("odMiesiaca", FieldTypes.DecimalNumber, "pit.pole.od_miesiaca", 40, "pit.sekcja.odliczenie", Min: 1m, Max: 12m, Editable: e),
            new("rokStraty", FieldTypes.DecimalNumber, "pit.pole.rok_straty", 50, "pit.sekcja.odliczenie", Min: 2000m, Max: 2200m, Editable: e, VisibleWhen: new FieldCondition("rodzaj", "eq", ["Strata"])),
            new("opis", FieldTypes.Text, "pit.pole.opis", 60, "pit.sekcja.odliczenie", MaxLength: WplataPit.MaksymalnaDlugoscOpisu, Editable: e),
        ];
    }
}

internal sealed class WplataPitFormularz : IFieldMetadataProvider<WplataPitDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<WplataPitDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("pit.edycja");
        return
        [
            new("data", FieldTypes.Date, "pit.pole.data", 10, "pit.sekcja.wplata", Required: true, Editable: e),
            new("okres", FieldTypes.Text, "pit.pole.okres_wplaty", 20, "pit.sekcja.wplata", Required: true, MaxLength: 7, Pattern: PitWzorce.OkresWplaty, Editable: e),
            new("kwota", FieldTypes.Money, "pit.pole.kwota", 30, "pit.sekcja.wplata", Required: true, Min: 0.01m, Max: WplataPit.MaksymalnaKwota, Editable: e),
            new("opis", FieldTypes.Text, "pit.pole.opis", 40, "pit.sekcja.wplata", MaxLength: WplataPit.MaksymalnaDlugoscOpisu, Editable: e),
        ];
    }
}

internal sealed class PitZaliczkiUklad(FormMetadataCatalog katalog) : ListaUkladZasob<ZaliczkaPitDto>(katalog)
{
    public override string Klucz => PitUklady.Zaliczki;

    public override string Nazwa => "Zaliczki PIT — lista";

    public override string WymaganeUprawnienie => "pit.odczyt";
}

internal sealed class PitOdliczeniaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<OdliczeniePitDto>(katalog)
{
    public override string Klucz => PitUklady.Odliczenia;

    public override string Nazwa => "Odliczenia PIT — lista";

    public override string WymaganeUprawnienie => "pit.odczyt";
}

internal sealed class PitStratyUklad(FormMetadataCatalog katalog) : ListaUkladZasob<StrataPitDto>(katalog)
{
    public override string Klucz => PitUklady.Straty;

    public override string Nazwa => "Straty z lat ubiegłych — lista";

    public override string WymaganeUprawnienie => "pit.odczyt";
}

internal sealed class PitWplatyUklad(FormMetadataCatalog katalog) : ListaUkladZasob<WplataPitDto>(katalog)
{
    public override string Klucz => PitUklady.Wplaty;

    public override string Nazwa => "Wpłaty PIT — lista";

    public override string WymaganeUprawnienie => "pit.odczyt";
}

internal sealed class PitZaliczkaUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<ZaliczkaPitDto>(katalog)
{
    public override string Klucz => PitUklady.Zaliczka;

    public override string Nazwa => "Zaliczka PIT — formularz";

    public override string WymaganeUprawnienie => "pit.odczyt";
}

internal sealed class PitOdliczenieUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<OdliczeniePitDane>(katalog)
{
    public override string Klucz => PitUklady.Odliczenie;

    public override string Nazwa => "Odliczenie PIT — formularz";

    public override string WymaganeUprawnienie => "pit.odczyt";
}

internal sealed class PitWplataUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<WplataPitDane>(katalog)
{
    public override string Klucz => PitUklady.Wplata;

    public override string Nazwa => "Wpłata PIT — formularz";

    public override string WymaganeUprawnienie => "pit.odczyt";
}

public sealed record PitMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyZaliczekPit : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyOdliczenPit : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyStratPit : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyWplatPit : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record MetadaneZaliczkiPit : IQuery<PitMetadaneFormularza>, ITenantScoped;

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record MetadaneOdliczeniaPit : IQuery<PitMetadaneFormularza>, ITenantScoped;

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record MetadaneWplatyPit : IQuery<PitMetadaneFormularza>, ITenantScoped;

internal sealed class PitMetadaneHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady) :
    IRequestHandler<MetadaneListyZaliczekPit, Result<ListMetadata>>,
    IRequestHandler<MetadaneListyOdliczenPit, Result<ListMetadata>>,
    IRequestHandler<MetadaneListyStratPit, Result<ListMetadata>>,
    IRequestHandler<MetadaneListyWplatPit, Result<ListMetadata>>,
    IRequestHandler<MetadaneZaliczkiPit, Result<PitMetadaneFormularza>>,
    IRequestHandler<MetadaneOdliczeniaPit, Result<PitMetadaneFormularza>>,
    IRequestHandler<MetadaneWplatyPit, Result<PitMetadaneFormularza>>
{
    public Task<Result<ListMetadata>> Handle(MetadaneListyZaliczekPit request, CancellationToken cancellationToken) => ListaAsync<ZaliczkaPitDto>(PitUklady.Zaliczki, cancellationToken);

    public Task<Result<ListMetadata>> Handle(MetadaneListyOdliczenPit request, CancellationToken cancellationToken) => ListaAsync<OdliczeniePitDto>(PitUklady.Odliczenia, cancellationToken);

    public Task<Result<ListMetadata>> Handle(MetadaneListyStratPit request, CancellationToken cancellationToken) => ListaAsync<StrataPitDto>(PitUklady.Straty, cancellationToken);

    public Task<Result<ListMetadata>> Handle(MetadaneListyWplatPit request, CancellationToken cancellationToken) => ListaAsync<WplataPitDto>(PitUklady.Wplaty, cancellationToken);

    public Task<Result<PitMetadaneFormularza>> Handle(MetadaneZaliczkiPit request, CancellationToken cancellationToken) => FormularzAsync<ZaliczkaPitDto>(PitUklady.Zaliczka, cancellationToken);

    public Task<Result<PitMetadaneFormularza>> Handle(MetadaneOdliczeniaPit request, CancellationToken cancellationToken) => FormularzAsync<OdliczeniePitDane>(PitUklady.Odliczenie, cancellationToken);

    public Task<Result<PitMetadaneFormularza>> Handle(MetadaneWplatyPit request, CancellationToken cancellationToken) => FormularzAsync<WplataPitDane>(PitUklady.Wplata, cancellationToken);

    private async Task<Result<ListMetadata>> ListaAsync<T>(string uklad, CancellationToken ct)
        where T : class =>
        await uklady.ZastosujListeAsync(uklad, catalog.List<T>(await KontekstAsync(ct).ConfigureAwait(false)), ct).ConfigureAwait(false);

    private async Task<Result<PitMetadaneFormularza>> FormularzAsync<T>(string klucz, CancellationToken ct)
        where T : class
    {
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            klucz, catalog.Fields(new FormMetadataContext<T>(null, await KontekstAsync(ct).ConfigureAwait(false))), ct).ConfigureAwait(false);
        return new PitMetadaneFormularza(pola, uklad);
    }

    private async Task<ActionContext> KontekstAsync(CancellationToken ct) => new((await permissions.GetAsync(ct).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
}
