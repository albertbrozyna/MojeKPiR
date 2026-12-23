using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Application.Zus;

/// <summary>Zasoby układów interfejsu ZUS (ADR-062).</summary>
public static class ZusUklady
{
    public const string Skladki = "zus.skladki.lista";
    public const string Miesiac = "zus.skladki";
    public const string Platnosci = "zus.platnosci.lista";
    public const string Platnosc = "zus.platnosc";
    public const string Ustawienia = "zus.ustawienia.lista";
    public const string Ustawienie = "zus.ustawienia";
}

internal sealed class SkladkiZusListMetadataProvider(IEnumerable<IWariantSkladekSpolecznych> warianty) : IListMetadataProvider<SkladkiZusDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("miesiac", "zus.pole.miesiac", FieldTypes.Text, 10),
            new("status", "zus.pole.status", FieldTypes.Enum, 20, Options: [.. StatusySkladekZus.Wszystkie.Select(s => new FieldOption(s, $"zus.status.{s}"))]),
            new("wariant", "zus.pole.wariant", FieldTypes.Enum, 30, Options: [.. warianty.Select(w => new FieldOption(w.Kod, $"zus.wariant.{w.Kod}"))]),
            new("spoleczneRazem", "zus.pole.spoleczne", FieldTypes.Money, 40),
            new("zdrowotna", "zus.pole.zdrowotna", FieldTypes.Money, 50),
            new("razem", "zus.pole.razem", FieldTypes.Money, 60),
            new("zaplacono", "zus.pole.zaplacono", FieldTypes.Money, 70),
            new("doZaplaty", "zus.pole.do_zaplaty", FieldTypes.Money, 80),
            new("termin", "zus.pole.termin", FieldTypes.Date, 90),
        ],
        [new("rok", "zus.filtr.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class PlatnosciZusListMetadataProvider : IListMetadataProvider<PlatnoscZusDto>
{
    internal static IReadOnlyList<FieldOption> Rodzaje => [.. Enum.GetNames<RodzajPlatnosciZus>().Select(r => new FieldOption(r, $"zus.rodzaj_platnosci.{r}"))];

    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("data", "zus.pole.data", FieldTypes.Date, 10),
            new("miesiac", "zus.pole.za_miesiac", FieldTypes.Text, 20),
            new("rodzaj", "zus.pole.rodzaj", FieldTypes.Enum, 30, Options: Rodzaje),
            new("kwota", "zus.pole.kwota", FieldTypes.Money, 40),
            new("spoleczne", "zus.pole.spoleczne", FieldTypes.Money, 50),
            new("zdrowotna", "zus.pole.zdrowotna", FieldTypes.Money, 60),
            new("fundusze", "zus.pole.fundusze", FieldTypes.Money, 70),
            new("opis", "zus.pole.opis", FieldTypes.Text, 80),
        ],
        [new("rok", "zus.filtr.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class UstawieniaZusListMetadataProvider : IListMetadataProvider<UstawieniaZusDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("obowiazujeOd", "zus.pole.obowiazuje_od", FieldTypes.Date, 10),
            new("dobrowolneChorobowe", "zus.pole.dobrowolne_chorobowe", FieldTypes.Boolean, 20),
            new("stopaWypadkowa", "zus.pole.stopa_wypadkowa", FieldTypes.DecimalNumber, 30),
            new("zadeklarowanaPodstawa", "zus.pole.zadeklarowana_podstawa", FieldTypes.Money, 40),
            new("bezFunduszy", "zus.pole.bez_funduszy", FieldTypes.Boolean, 50),
            new("skladkiWKosztach", "zus.pole.skladki_w_kosztach", FieldTypes.Boolean, 60),
        ],
        [],
        []);
}

internal sealed class SkladkiZusFormularz : IFieldMetadataProvider<SkladkiZusDto>
{
    private const string Spoleczne = "zus.sekcja.spoleczne";
    private const string Zdrowotna = "zus.sekcja.zdrowotna";
    private const string Wynik = "zus.sekcja.wynik";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<SkladkiZusDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return
        [
            new("podstawaSpoleczna", FieldTypes.Money, "zus.pole.podstawa_spoleczna", 10, Spoleczne, Editable: false),
            new("emerytalna", FieldTypes.Money, "zus.pole.emerytalna", 20, Spoleczne, Editable: false),
            new("rentowa", FieldTypes.Money, "zus.pole.rentowa", 30, Spoleczne, Editable: false),
            new("chorobowa", FieldTypes.Money, "zus.pole.chorobowa", 40, Spoleczne, Editable: false),
            new("wypadkowa", FieldTypes.Money, "zus.pole.wypadkowa", 50, Spoleczne, Editable: false),
            new("spoleczneRazem", FieldTypes.Money, "zus.pole.spoleczne", 60, Spoleczne, Editable: false),
            new("funduszPracy", FieldTypes.Money, "zus.pole.fundusz_pracy", 70, Spoleczne, Editable: false),
            new("funduszSolidarnosciowy", FieldTypes.Money, "zus.pole.fundusz_solidarnosciowy", 80, Spoleczne, Editable: false),
            new("podstawaObliczenZdrowotnej", FieldTypes.Money, "zus.pole.podstawa_obliczen", 90, Zdrowotna, Editable: false),
            new("podstawaZdrowotna", FieldTypes.Money, "zus.pole.podstawa_zdrowotna", 100, Zdrowotna, Editable: false),
            new("zdrowotna", FieldTypes.Money, "zus.pole.zdrowotna", 110, Zdrowotna, Editable: false),
            new("razem", FieldTypes.Money, "zus.pole.razem", 120, Wynik, Editable: false),
            new("termin", FieldTypes.Date, "zus.pole.termin", 130, Wynik, Editable: false),
            new("zaplacono", FieldTypes.Money, "zus.pole.zaplacono", 140, Wynik, Editable: false),
            new("doZaplaty", FieldTypes.Money, "zus.pole.do_zaplaty", 150, Wynik, Editable: false),
            new("uzasadnienie", FieldTypes.Text, "zus.pole.uzasadnienie", 160, Wynik, MaxLength: SkladkiZus.MaksymalnaDlugoscUzasadnienia, Editable: context.Permissions.Has("zus.zatwierdz")),
        ];
    }
}

internal sealed class PlatnoscZusFormularz : IFieldMetadataProvider<PlatnoscZusDane>
{
    private const string Wplata = "zus.sekcja.wplata";
    private const string Podzial = "zus.sekcja.podzial";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PlatnoscZusDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("zus.edycja");
        return
        [
            new("data", FieldTypes.Date, "zus.pole.data", 10, Wplata, Required: true, Editable: e),
            new("miesiac", FieldTypes.Text, "zus.pole.za_miesiac_format", 20, Wplata, Required: true, MaxLength: 7, Pattern: ZusSupport.WzorzecMiesiaca, Editable: e),
            new("rodzaj", FieldTypes.Enum, "zus.pole.rodzaj", 30, Wplata, Options: PlatnosciZusListMetadataProvider.Rodzaje, Editable: e),
            new("kwota", FieldTypes.Money, "zus.pole.kwota", 40, Wplata, Required: true, Min: 0.01m, Max: UstawieniaZus.MaksymalnaKwota, Editable: e),
            new("opis", FieldTypes.Text, "zus.pole.opis", 50, Wplata, MaxLength: PlatnoscZus.MaksymalnaDlugoscOpisu, Editable: e),
            new("spoleczne", FieldTypes.Money, "zus.pole.spoleczne", 60, Podzial, Min: 0m, Max: UstawieniaZus.MaksymalnaKwota, Editable: e),
            new("zdrowotna", FieldTypes.Money, "zus.pole.zdrowotna", 70, Podzial, Min: 0m, Max: UstawieniaZus.MaksymalnaKwota, Editable: e),
            new("fundusze", FieldTypes.Money, "zus.pole.fundusze", 80, Podzial, Min: 0m, Max: UstawieniaZus.MaksymalnaKwota, Editable: e),
        ];
    }
}

internal sealed class UstawieniaZusFormularz : IFieldMetadataProvider<UstawieniaZusDane>
{
    private const string Skladki = "zus.sekcja.ustawienia";
    private const string Poprzedni = "zus.sekcja.poprzedni_rok";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<UstawieniaZusDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("zus.edycja");
        const decimal max = UstawieniaZus.MaksymalnaKwota;
        return
        [
            new("obowiazujeOd", FieldTypes.Date, "zus.pole.obowiazuje_od", 10, Skladki, Required: true, Editable: e),
            new("dobrowolneChorobowe", FieldTypes.Boolean, "zus.pole.dobrowolne_chorobowe", 20, Skladki, Editable: e),
            new("stopaWypadkowa", FieldTypes.DecimalNumber, "zus.pole.stopa_wypadkowa", 30, Skladki, Min: 0m, Max: 100m, Editable: e),
            new("zadeklarowanaPodstawa", FieldTypes.Money, "zus.pole.zadeklarowana_podstawa", 40, Skladki, Min: 0m, Max: max, Editable: e),
            new("bezFunduszy", FieldTypes.Boolean, "zus.pole.bez_funduszy", 50, Skladki, Editable: e),
            new("skladkiWKosztach", FieldTypes.Boolean, "zus.pole.skladki_w_kosztach", 60, Skladki, Editable: e),
            new("przychodPoprzedniegoRoku", FieldTypes.Money, "zus.pole.przychod_poprzedni", 70, Poprzedni, Min: 0m, Max: max, Editable: e),
            new("dochodPoprzedniegoRoku", FieldTypes.Money, "zus.pole.dochod_poprzedni", 80, Poprzedni, Min: -max, Max: max, Editable: e),
            new("dniPoprzedniegoRoku", FieldTypes.DecimalNumber, "zus.pole.dni_poprzedni", 90, Poprzedni, Min: 0m, Max: 366m, Editable: e),
            new("zdrowotnaWgPoprzedniegoRoku", FieldTypes.Boolean, "zus.pole.zdrowotna_wg_poprzedniego", 100, Poprzedni, Editable: e),
        ];
    }
}

internal sealed class ZusSkladkiUklad(FormMetadataCatalog katalog) : ListaUkladZasob<SkladkiZusDto>(katalog)
{
    public override string Klucz => ZusUklady.Skladki;

    public override string Nazwa => "Składki ZUS — lista";

    public override string WymaganeUprawnienie => "zus.odczyt";
}

internal sealed class ZusPlatnosciUklad(FormMetadataCatalog katalog) : ListaUkladZasob<PlatnoscZusDto>(katalog)
{
    public override string Klucz => ZusUklady.Platnosci;

    public override string Nazwa => "Wpłaty do ZUS — lista";

    public override string WymaganeUprawnienie => "zus.odczyt";
}

internal sealed class ZusUstawieniaListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<UstawieniaZusDto>(katalog)
{
    public override string Klucz => ZusUklady.Ustawienia;

    public override string Nazwa => "Ustawienia ZUS — lista";

    public override string WymaganeUprawnienie => "zus.odczyt";
}

internal sealed class ZusMiesiacUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<SkladkiZusDto>(katalog)
{
    public override string Klucz => ZusUklady.Miesiac;

    public override string Nazwa => "Składki ZUS — miesiąc";

    public override string WymaganeUprawnienie => "zus.odczyt";
}

internal sealed class ZusPlatnoscUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<PlatnoscZusDane>(katalog)
{
    public override string Klucz => ZusUklady.Platnosc;

    public override string Nazwa => "Wpłata do ZUS — formularz";

    public override string WymaganeUprawnienie => "zus.odczyt";
}

internal sealed class ZusUstawieniaUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<UstawieniaZusDane>(katalog)
{
    public override string Klucz => ZusUklady.Ustawienie;

    public override string Nazwa => "Ustawienia ZUS — formularz";

    public override string WymaganeUprawnienie => "zus.odczyt";
}

public sealed record ZusMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record MetadaneListySkladekZus : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyPlatnosciZus : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyUstawienZus : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record MetadaneSkladekZus : IQuery<ZusMetadaneFormularza>, ITenantScoped;

[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record MetadanePlatnosciZus : IQuery<ZusMetadaneFormularza>, ITenantScoped;

[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record MetadaneUstawienZus : IQuery<ZusMetadaneFormularza>, ITenantScoped;

internal sealed class ZusMetadaneHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady) :
    IRequestHandler<MetadaneListySkladekZus, Result<ListMetadata>>, IRequestHandler<MetadaneListyPlatnosciZus, Result<ListMetadata>>,
    IRequestHandler<MetadaneListyUstawienZus, Result<ListMetadata>>, IRequestHandler<MetadaneSkladekZus, Result<ZusMetadaneFormularza>>,
    IRequestHandler<MetadanePlatnosciZus, Result<ZusMetadaneFormularza>>, IRequestHandler<MetadaneUstawienZus, Result<ZusMetadaneFormularza>>
{
    public Task<Result<ListMetadata>> Handle(MetadaneListySkladekZus request, CancellationToken cancellationToken) => ListaAsync<SkladkiZusDto>(ZusUklady.Skladki, cancellationToken);

    public Task<Result<ListMetadata>> Handle(MetadaneListyPlatnosciZus request, CancellationToken cancellationToken) => ListaAsync<PlatnoscZusDto>(ZusUklady.Platnosci, cancellationToken);

    public Task<Result<ListMetadata>> Handle(MetadaneListyUstawienZus request, CancellationToken cancellationToken) => ListaAsync<UstawieniaZusDto>(ZusUklady.Ustawienia, cancellationToken);

    public Task<Result<ZusMetadaneFormularza>> Handle(MetadaneSkladekZus request, CancellationToken cancellationToken) => FormularzAsync<SkladkiZusDto>(ZusUklady.Miesiac, cancellationToken);

    public Task<Result<ZusMetadaneFormularza>> Handle(MetadanePlatnosciZus request, CancellationToken cancellationToken) => FormularzAsync<PlatnoscZusDane>(ZusUklady.Platnosc, cancellationToken);

    public Task<Result<ZusMetadaneFormularza>> Handle(MetadaneUstawienZus request, CancellationToken cancellationToken) => FormularzAsync<UstawieniaZusDane>(ZusUklady.Ustawienie, cancellationToken);

    private async Task<Result<ListMetadata>> ListaAsync<T>(string uklad, CancellationToken ct)
        where T : class =>
        await uklady.ZastosujListeAsync(uklad, catalog.List<T>(await KontekstAsync(ct).ConfigureAwait(false)), ct).ConfigureAwait(false);

    private async Task<Result<ZusMetadaneFormularza>> FormularzAsync<T>(string klucz, CancellationToken ct)
        where T : class
    {
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            klucz, catalog.Fields(new FormMetadataContext<T>(null, await KontekstAsync(ct).ConfigureAwait(false))), ct).ConfigureAwait(false);
        return new ZusMetadaneFormularza(pola, uklad);
    }

    private async Task<ActionContext> KontekstAsync(CancellationToken ct) => new((await permissions.GetAsync(ct).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
}
