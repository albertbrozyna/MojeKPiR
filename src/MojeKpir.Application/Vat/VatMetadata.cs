using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

/// <summary>Zasoby układów interfejsu VAT (ADR-062).</summary>
public static class VatUklady
{
    public const string Ewidencja = "vat.ewidencja.lista";
    public const string Ujecie = "vat.zapis.ujecie";
    public const string Rozliczenia = "vat.rozliczenia.lista";
    public const string Rozliczenie = "vat.rozliczenie";
}

internal sealed class ZapisVatListMetadataProvider : IListMetadataProvider<ZapisVatDto>
{
    private static IReadOnlyList<FieldOption> Opcje<T>(string klucz)
        where T : struct, Enum => [.. Enum.GetNames<T>().Select(n => new FieldOption(n, $"{klucz}.{n}"))];

    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("numer", "vat.pole.numer", FieldTypes.Text, 10, Sortable: true, SortKey: "numer"),
            new("rejestr", "vat.pole.rejestr", FieldTypes.Enum, 20, Options: Opcje<RejestrVat>("vat.rejestr")),
            new("rodzaj", "vat.pole.rodzaj", FieldTypes.Enum, 25, Options: Opcje<RodzajZapisuVat>("vat.rodzaj")),
            new("miesiac", "vat.pole.miesiac", FieldTypes.Text, 30, Sortable: true, SortKey: "miesiac"),
            new("dataVat", "vat.pole.data_vat", FieldTypes.Date, 40, Sortable: true, SortKey: "dataVat"),
            new("kontrahent.nazwa", "vat.pole.kontrahent", FieldTypes.Text, 50),
            new("kontrahent.nip", "vat.pole.nip", FieldTypes.Text, 55),
            new("nettoRazem", "faktura.pole.netto", FieldTypes.Money, 60),
            new("vatRazem", "faktura.pole.vat", FieldTypes.Money, 70),
            new("kwotaPodatku", "vat.pole.kwota_podatku", FieldTypes.Money, 80),
            new("status", "vat.pole.status", FieldTypes.Enum, 90, Options: Opcje<StatusZapisuVat>("vat.status")),
            new("powodOczekiwania", "vat.pole.powod", FieldTypes.Enum, 95, Options: [.. PowodyOczekiwaniaVat.Wszystkie.Select(p => new FieldOption(p, $"vat.powod.{p}"))]),
            new("rozliczony", "vat.pole.rozliczony", FieldTypes.Boolean, 100),
        ],
        [
            new("rejestr", "vat.pole.rejestr", FieldTypes.Enum, Opcje<RejestrVat>("vat.rejestr")),
            new("miesiac", "vat.filtr.miesiac", FieldTypes.Text),
            new("status", "vat.pole.status", FieldTypes.Enum, Opcje<StatusZapisuVat>("vat.status")),
            new("q", "vat.filtr.q", FieldTypes.Text),
        ],
        ["dataVat", "numer", "miesiac"]);
}

internal sealed class RozliczenieVatListMetadataProvider : IListMetadataProvider<RozliczenieVatDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("nazwa", "vat.pole.okres", FieldTypes.Text, 10),
            new("status", "vat.pole.status", FieldTypes.Enum, 20, Options: [.. StatusyRozliczeniaVat.Wszystkie.Select(s => new FieldOption(s, $"vat.rozliczenie_status.{s}"))]),
            new("vatNalezny", "vat.pole.nalezny", FieldTypes.Money, 30),
            new("vatNaliczony", "vat.pole.naliczony", FieldTypes.Money, 40),
            new("zPrzeniesienia", "vat.pole.z_przeniesienia", FieldTypes.Money, 50),
            new("doWplaty", "vat.pole.do_wplaty", FieldTypes.Money, 60),
            new("zaplacono", "vat.pole.zaplacono", FieldTypes.Money, 62),
            new("pozostaloDoZaplaty", "vat.pole.pozostalo_do_zaplaty", FieldTypes.Money, 64),
            new("doZwrotu", "vat.pole.do_zwrotu", FieldTypes.Money, 70),
            new("doPrzeniesienia", "vat.pole.do_przeniesienia", FieldTypes.Money, 80),
            new("termin", "vat.pole.termin", FieldTypes.Date, 90),
        ],
        [new("rok", "vat.filtr.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class UjecieZapisuVatFormularz : IFieldMetadataProvider<UjecieZapisuVatDane>
{
    private const string Sekcja = "vat.sekcja.ujecie";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<UjecieZapisuVatDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("vat.edycja");
        return
        [
            new("data", FieldTypes.Date, "vat.pole.data_ujecia", 10, Sekcja, Editable: e),
            new("miesiac", FieldTypes.Text, "vat.pole.miesiac_odliczenia", 20, Sekcja, MaxLength: 7, Pattern: VatSupport.WzorzecMiesiaca, Editable: e),
            new("uzasadnienie", FieldTypes.Text, "vat.pole.uzasadnienie", 30, Sekcja, MaxLength: ZapisVat.MaksymalnaDlugoscUzasadnienia, Editable: e),
        ];
    }
}

/// <summary>Terminy zwrotu na dzień rozliczenia — z danych reguł.</summary>
public sealed class VatTerminyKontekst(IRuleSetResolver reguly, TimeProvider time)
{
    public IReadOnlyList<FieldOption> Terminy { get; private set; } = [];

    public async Task ZaladujAsync(DateOnly? dzien, CancellationToken cancellationToken)
    {
        var zasady = (await reguly.ForAsync(dzien ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), cancellationToken).ConfigureAwait(false)).Get(VatRuleKeys.Zasady);
        Terminy = zasady.IsSuccess ? [.. zasady.Value.TerminyZwrotu.Select(t => new FieldOption(t.Kod, $"vat.termin_zwrotu.{t.Kod}"))] : [];
    }
}

internal sealed class RozliczenieVatFormularz(VatTerminyKontekst terminy) : IFieldMetadataProvider<RozliczenieVatDto>
{
    private const string Podatek = "vat.sekcja.podatek";
    private const string Wynik = "vat.sekcja.wynik";
    private const string Decyzje = "vat.sekcja.decyzje";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<RozliczenieVatDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("vat.zatwierdz");
        return
        [
            new("vatNalezny", FieldTypes.Money, "vat.pole.nalezny", 10, Podatek, Editable: false),
            new("vatNaliczony", FieldTypes.Money, "vat.pole.naliczony", 20, Podatek, Editable: false),
            new("zPrzeniesienia", FieldTypes.Money, "vat.pole.z_przeniesienia", 30, Podatek, Min: 0m, Max: Faktura.MaksymalnaKwota,
                Editable: e && context.Resource is not { ZPrzeniesieniaZPoprzedniego: true }),
            new("doWplaty", FieldTypes.Money, "vat.pole.do_wplaty", 40, Wynik, Editable: false),
            new("zaplacono", FieldTypes.Money, "vat.pole.zaplacono", 42, Wynik, Editable: false),
            new("pozostaloDoZaplaty", FieldTypes.Money, "vat.pole.pozostalo_do_zaplaty", 44, Wynik, Editable: false),
            new("nadwyzka", FieldTypes.Money, "vat.pole.nadwyzka", 50, Wynik, Editable: false),
            new("doPrzeniesienia", FieldTypes.Money, "vat.pole.do_przeniesienia", 60, Wynik, Editable: false),
            new("termin", FieldTypes.Date, "vat.pole.termin", 70, Wynik, Editable: false),
            new("doZwrotu", FieldTypes.Money, "vat.pole.do_zwrotu", 80, Decyzje, Min: 0m, Max: Faktura.MaksymalnaKwota, Editable: e),
            new("terminZwrotu", FieldTypes.Enum, "vat.pole.termin_zwrotu", 90, Decyzje, Options: terminy.Terminy, Editable: e),
            new("uzasadnienie", FieldTypes.Text, "vat.pole.uzasadnienie_korekty", 100, Decyzje, MaxLength: ZapisVat.MaksymalnaDlugoscUzasadnienia, Editable: e),
        ];
    }
}

internal sealed class VatEwidencjaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<ZapisVatDto>(katalog)
{
    public override string Klucz => VatUklady.Ewidencja;

    public override string Nazwa => "Ewidencja VAT — lista";

    public override string WymaganeUprawnienie => "vat.odczyt";
}

internal sealed class VatRozliczeniaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<RozliczenieVatDto>(katalog)
{
    public override string Klucz => VatUklady.Rozliczenia;

    public override string Nazwa => "Rozliczenia VAT — lista";

    public override string WymaganeUprawnienie => "vat.odczyt";
}

internal sealed class VatUjecieUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<UjecieZapisuVatDane>(katalog)
{
    public override string Klucz => VatUklady.Ujecie;

    public override string Nazwa => "Ewidencja VAT — okres ujęcia";

    public override string WymaganeUprawnienie => "vat.odczyt";
}

internal sealed class VatRozliczenieUklad(FormMetadataCatalog katalog, VatTerminyKontekst terminy) : FormularzUkladZasob<RozliczenieVatDto>(katalog)
{
    public override string Klucz => VatUklady.Rozliczenie;

    public override string Nazwa => "Rozliczenie VAT — formularz";

    public override string WymaganeUprawnienie => "vat.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => terminy.ZaladujAsync(null, cancellationToken);
}

public sealed record VatMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyZapisowVat : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyRozliczenVat : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record MetadaneUjeciaVat : IQuery<VatMetadaneFormularza>, ITenantScoped;

/// <summary>Metadane formularza rozliczenia; <paramref name="Okres"/> (<c>RRRR-MM</c>) ustala edytowalność kwoty z przeniesienia i terminy zwrotu.</summary>
[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record MetadaneRozliczeniaVat(string? Okres) : IQuery<VatMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneListyZapisowVatHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyZapisowVat, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyZapisowVat request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            VatUklady.Ewidencja, catalog.List<ZapisVatDto>(await VatMetadaneSupport.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
}

internal sealed class MetadaneListyRozliczenVatHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyRozliczenVat, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyRozliczenVat request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            VatUklady.Rozliczenia, catalog.List<RozliczenieVatDto>(await VatMetadaneSupport.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
}

internal sealed class MetadaneUjeciaVatHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneUjeciaVat, Result<VatMetadaneFormularza>>
{
    public async Task<Result<VatMetadaneFormularza>> Handle(MetadaneUjeciaVat request, CancellationToken cancellationToken)
    {
        var context = await VatMetadaneSupport.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false);
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            VatUklady.Ujecie, catalog.Fields(new FormMetadataContext<UjecieZapisuVatDane>(null, context)), cancellationToken).ConfigureAwait(false);
        return new VatMetadaneFormularza(pola, uklad);
    }
}

internal sealed class MetadaneRozliczeniaVatHandler(
    ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady, VatTerminyKontekst terminy, RozliczanieVat rozliczanie)
    : IRequestHandler<MetadaneRozliczeniaVat, Result<VatMetadaneFormularza>>
{
    public async Task<Result<VatMetadaneFormularza>> Handle(MetadaneRozliczeniaVat request, CancellationToken cancellationToken)
    {
        RozliczenieVatDto? zasob = null;
        var miesiac = OkresyVat.ParsujMiesiac(request.Okres);
        if (miesiac is { } m && await rozliczanie.OkresAsync(m, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } okres
            && await rozliczanie.WyliczAsync(okres.Value, null, null, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } w)
        {
            zasob = w.Value.Dto;
        }

        await terminy.ZaladujAsync(zasob?.OkresDo ?? miesiac, cancellationToken).ConfigureAwait(false);
        var context = await VatMetadaneSupport.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false);
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            VatUklady.Rozliczenie, catalog.Fields(new FormMetadataContext<RozliczenieVatDto>(zasob, context)), cancellationToken).ConfigureAwait(false);
        return new VatMetadaneFormularza(pola, uklad);
    }
}

internal static class VatMetadaneSupport
{
    public static async Task<ActionContext> KontekstAsync(ICurrentPermissions permissions, CancellationToken cancellationToken) =>
        new((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
}
