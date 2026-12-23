using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Adopcja pól własnych przez dokument zakupu (wzorzec: docs/CUSTOM-FIELDS.md).</summary>
internal static class ZakupPolaWlasne
{
    public const string EntityType = ZakupySupport.TypZasobu;
}

internal sealed class ZakupCustomFieldsHost : ICustomFieldsHost
{
    public string EntityType => ZakupPolaWlasne.EntityType;

    public string DisplayName => "Dokument zakupu";

    public Type EntityClrType => typeof(DokumentZakupu);

    public string WritePermission => "zakupy.edycja";
}

internal sealed class ZakupReferenceTarget(IDokumentZakupuRepository zakupy) : ICustomFieldReferenceTarget
{
    public string EntityType => ZakupPolaWlasne.EntityType;

    public async Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        await zakupy.GetAsync(new DokumentZakupuId(id), cancellationToken).ConfigureAwait(false) is not null;
}

internal sealed class ZakupCustomFieldsFormMetadata(ICustomFieldsService service, CustomFieldRegistry registry) : IFieldMetadataProvider<DokumentZakupuDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DokumentZakupuDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return CustomFieldsMetadata.Fields(registry.Host(ZakupPolaWlasne.EntityType)!, service, registry, context.Permissions, context.Resource is null or { Szkic: true });
    }
}

internal sealed class ZakupCustomFieldsListMetadata(ICustomFieldsService service, CustomFieldRegistry registry) : IListMetadataProvider<DokumentZakupuDto>
{
    public ListMetadata Get(ActionContext permissions) => CustomFieldsMetadata.List(registry.Host(ZakupPolaWlasne.EntityType)!, service, registry);
}

/// <summary>Zasoby układów interfejsu dokumentu zakupu (ADR-062).</summary>
public static class ZakupUklady
{
    public const string Lista = "zakup.lista";
    public const string Formularz = "zakup.formularz";
    public const string Pozycja = "zakup.pozycja";
}

/// <summary>Model pola pozycji zakupu (nazwy zgodne z <see cref="PozycjaZakupuDane"/>).</summary>
public sealed record PozycjaZakupuFormularz;

/// <summary>Kategorie i stawki VAT na dzień dokumentu — z danych reguł i ustawień firmy.</summary>
public sealed class ZakupSlownikiKontekst(IRuleSetResolver reguly, KategorieKosztowRejestr kategorie)
{
    public IReadOnlyList<FieldOption> Kategorie { get; private set; } = [];

    public IReadOnlyList<FieldOption>? Stawki { get; private set; }

    public async Task ZaladujAsync(DateOnly? naDzien, IReadOnlyCollection<string> uzyteKategorie, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uzyteKategorie);
        var dzien = naDzien ?? kategorie.Dzis;
        var stawki = (await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false)).Get(RuleKeys.VatStawki);
        Stawki = stawki.IsSuccess ? [.. stawki.Value.Select(s => new FieldOption(s, $"faktura.stawka.{s}"))] : null;
        var wszystkie = await kategorie.WszystkieAsync(dzien, cancellationToken).ConfigureAwait(false);
        Kategorie = wszystkie.IsSuccess
            ? [.. wszystkie.Value.Where(k => k.Aktywna || uzyteKategorie.Contains(k.Kod)).Select(k => new FieldOption(k.Kod, k.Nazwa))]
            : [];
    }
}

internal sealed class ZakupFieldMetadataProvider : IFieldMetadataProvider<DokumentZakupuDto>
{
    private const string Naglowek = "zakup.sekcja.dokument";
    private const string Dostawca = "zakup.sekcja.dostawca";
    private const string Waluta = "faktura.sekcja.waluta";
    private const string Platnosc = "faktura.sekcja.platnosc";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DokumentZakupuDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("zakupy.edycja") && context.Resource is null or { Szkic: true };
        return
        [
            new("numerObcy", FieldTypes.Text, "zakup.pole.numer_obcy", 10, Naglowek, Required: true, MaxLength: DokumentZakupu.MaksymalnaDlugoscNumeru, Editable: e),
            new("kontrahentId", FieldTypes.Lookup, "zakup.pole.dostawca", 20, Dostawca, Required: true, LookupSource: "/api/v1/kontrahenci", Editable: e),
            new("dataWystawienia", FieldTypes.Date, "faktura.pole.data_wystawienia", 30, Naglowek, Required: true, Editable: e),
            new("dataSprzedazy", FieldTypes.Date, "faktura.pole.data_sprzedazy", 40, Naglowek, Editable: e),
            new("dataWplywu", FieldTypes.Date, "zakup.pole.data_wplywu", 50, Naglowek, Editable: e),
            new("numerKsef", FieldTypes.Text, "zakup.pole.numer_ksef", 60, Naglowek, MaxLength: DokumentZakupu.MaksymalnaDlugoscNumeruKsef, Editable: e),
            new("waluta", FieldTypes.Text, "faktura.pole.waluta", 70, Waluta, MaxLength: 3, Pattern: "^[A-Z]{3}$", Editable: e, HasDefault: true),
            new("kursReczny", FieldTypes.DecimalNumber, "faktura.pole.kurs_reczny", 80, Waluta, Min: 0.000001m, Max: KursFaktury.MaksymalnyKurs, Editable: e),
            new("kursUzasadnienie", FieldTypes.Text, "faktura.pole.kurs_uzasadnienie", 90, Waluta, MaxLength: KursFaktury.MaksymalnaDlugoscUzasadnienia, Editable: e,
                VisibleWhen: new FieldCondition("kursReczny", "notEmpty")),
            new("terminPlatnosci", FieldTypes.Date, "faktura.pole.termin_platnosci", 100, Platnosc, Editable: e),
            new("uwagi", FieldTypes.Textarea, "faktura.pole.uwagi", 110, Platnosc, MaxLength: Faktura.MaksymalnaDlugoscUwag, Editable: e),
        ];
    }
}

internal sealed class PozycjaZakupuFieldMetadataProvider(ZakupSlownikiKontekst slowniki) : IFieldMetadataProvider<PozycjaZakupuFormularz>
{
    private const string Sekcja = "zakup.sekcja.pozycja";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PozycjaZakupuFormularz> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("zakupy.edycja");
        return
        [
            new("opis", FieldTypes.Text, "zakup.pozycja.opis", 10, Sekcja, Required: true, MaxLength: DokumentZakupu.MaksymalnaDlugoscOpisu, Editable: e),
            new("kategoria", FieldTypes.Enum, "zakup.pozycja.kategoria", 20, Sekcja, Required: true, Options: slowniki.Kategorie, Editable: e),
            new("netto", FieldTypes.DecimalNumber, "zakup.pozycja.netto", 30, Sekcja, Required: true, Min: 0m, Max: Faktura.MaksymalnaKwota, Editable: e),
            slowniki.Stawki is { } stawki
                ? new("stawkaVat", FieldTypes.Enum, "faktura.pozycja.stawka", 40, Sekcja, Options: stawki, Editable: e)
                : new("stawkaVat", FieldTypes.Text, "faktura.pozycja.stawka", 40, Sekcja, MaxLength: Faktura.MaksymalnaDlugoscStawki, Editable: e),
            new("vat", FieldTypes.DecimalNumber, "zakup.pozycja.vat", 50, Sekcja, Min: 0m, Max: Faktura.MaksymalnaKwota, Editable: e),
            new("procentVat", FieldTypes.DecimalNumber, "zakup.pozycja.procent_vat", 60, Sekcja, Min: 0m, Max: 100m, Editable: e),
            new("procentKup", FieldTypes.DecimalNumber, "zakup.pozycja.procent_kup", 70, Sekcja, Min: 0m, Max: 100m, Editable: e),
        ];
    }
}

internal sealed class ZakupListMetadataProvider(RejestrTypowDokumentow typy) : IListMetadataProvider<DokumentZakupuDto>
{
    private static readonly IReadOnlyList<FieldOption> Statusy =
        [.. Enum.GetNames<StatusDokumentuZakupu>().Select(s => new FieldOption(s, $"zakup.status.{s}"))];

    public ListMetadata Get(ActionContext permissions)
    {
        IReadOnlyList<FieldOption> opcjeTypow = [.. typy.Wszystkie.OfType<ITypDokumentuZakupu>().Select(t => new FieldOption(t.Kod, t.NazwaKlucz))];
        return new(
            [
                new("numerObcy", "zakup.pole.numer_obcy", FieldTypes.Text, 10, Sortable: true, SortKey: "numerObcy"),
                new("typDokumentu", "faktura.pole.typ", FieldTypes.Enum, 15, Options: opcjeTypow),
                new("dataWystawienia", "faktura.pole.data_wystawienia", FieldTypes.Date, 20, Sortable: true, SortKey: "dataWystawienia"),
                new("dostawca.nazwa", "zakup.pole.dostawca", FieldTypes.Text, 30),
                new("nettoRazem", "faktura.pole.netto", FieldTypes.Money, 40),
                new("vatRazem", "faktura.pole.vat", FieldTypes.Money, 50),
                new("bruttoRazem", "faktura.pole.brutto", FieldTypes.Money, 60, Sortable: true, SortKey: "brutto"),
                new("waluta", "faktura.pole.waluta", FieldTypes.Text, 65),
                new("kosztRazem", "zakup.pole.koszt", FieldTypes.Money, 68),
                new("status", "faktura.pole.status", FieldTypes.Enum, 70, Options: Statusy),
            ],
            [
                new("q", "zakup.filtr.q", FieldTypes.Text),
                new("status", "faktura.pole.status", FieldTypes.Enum, Statusy),
                new("typ", "faktura.pole.typ", FieldTypes.Enum, opcjeTypow),
                new("dataOd", "faktura.filtr.od", FieldTypes.Date),
                new("dataDo", "faktura.filtr.do", FieldTypes.Date),
            ],
            ["dataWystawienia", "numerObcy", "brutto", "utworzono"]);
    }
}

internal sealed class ZakupFormularzUklad(FormMetadataCatalog katalog, ICustomFieldsService poleWlasne) : FormularzUkladZasob<DokumentZakupuDto>(katalog)
{
    public override string Klucz => ZakupUklady.Formularz;

    public override string Nazwa => "Dokument zakupu — formularz";

    public override string WymaganeUprawnienie => "zakupy.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => poleWlasne.PreloadAsync(ZakupPolaWlasne.EntityType, cancellationToken);
}

internal sealed class ZakupPozycjaUklad(FormMetadataCatalog katalog, ZakupSlownikiKontekst slowniki) : FormularzUkladZasob<PozycjaZakupuFormularz>(katalog)
{
    public override string Klucz => ZakupUklady.Pozycja;

    public override string Nazwa => "Dokument zakupu — pozycja";

    public override string WymaganeUprawnienie => "zakupy.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => slowniki.ZaladujAsync(null, [], cancellationToken);
}

internal sealed class ZakupListaUklad(FormMetadataCatalog katalog, ICustomFieldsService poleWlasne) : ListaUkladZasob<DokumentZakupuDto>(katalog)
{
    public override string Klucz => ZakupUklady.Lista;

    public override string Nazwa => "Dokumenty zakupu — lista";

    public override string WymaganeUprawnienie => "zakupy.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => poleWlasne.PreloadAsync(ZakupPolaWlasne.EntityType, cancellationToken);
}

public sealed record ZakupMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, IReadOnlyList<FieldMetadata> PolaPozycji, UkladZastosowanyDto? Uklad = null);

[RequiresPermission("zakupy.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzaZakupu(Guid? Id, DateOnly? NaDzien) : IQuery<ZakupMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneFormularzaZakupuHandler(
    IDokumentZakupuRepository zakupy, ICurrentPermissions permissions, FormMetadataCatalog catalog, ICustomFieldsService poleWlasne, ZakupSlownikiKontekst slowniki, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneFormularzaZakupu, Result<ZakupMetadaneFormularza>>
{
    public async Task<Result<ZakupMetadaneFormularza>> Handle(MetadaneFormularzaZakupu request, CancellationToken cancellationToken)
    {
        DokumentZakupuDto? zasob = null;
        var dzien = request.NaDzien;
        if (request.Id is { } id)
        {
            if (await zakupy.GetAsync(new DokumentZakupuId(id), cancellationToken).ConfigureAwait(false) is not { } d)
            {
                return ZakupySupport.NieIstnieje;
            }

            zasob = DokumentZakupuDto.Z(d);
            dzien ??= FakturySupport.DzienRegul(d.DataWystawienia, d.DataSprzedazy);
        }

        await slowniki.ZaladujAsync(dzien, [.. zasob?.Pozycje.Select(p => p.Kategoria) ?? []], cancellationToken).ConfigureAwait(false);
        await poleWlasne.PreloadAsync(ZakupPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            ZakupUklady.Formularz, catalog.Fields(new FormMetadataContext<DokumentZakupuDto>(zasob, context)), cancellationToken).ConfigureAwait(false);
        var (polaPozycji, _) = await uklady.ZastosujFormularzAsync(
            ZakupUklady.Pozycja, catalog.Fields(new FormMetadataContext<PozycjaZakupuFormularz>(null, context)), cancellationToken).ConfigureAwait(false);
        if (zasob is { Szkic: false })
        {
            polaPozycji = [.. polaPozycji.Select(p => p with { Editable = false })];
        }

        return new ZakupMetadaneFormularza(pola, polaPozycji, uklad);
    }
}

[RequiresPermission("zakupy.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyZakupow : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneListyZakupowHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, ICustomFieldsService poleWlasne, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyZakupow, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyZakupow request, CancellationToken cancellationToken)
    {
        await poleWlasne.PreloadAsync(ZakupPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return await uklady.ZastosujListeAsync(
            ZakupUklady.Lista, catalog.List<DokumentZakupuDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>())), cancellationToken).ConfigureAwait(false);
    }
}
