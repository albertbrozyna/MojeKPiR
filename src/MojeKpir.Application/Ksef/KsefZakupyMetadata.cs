using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>Zasoby układów ekranu „Zakupy z KSeF” (ADR-062/097).</summary>
public static class KsefZakupyUklady
{
    public const string Lista = "ksef.zakupy";
    public const string Ustawienia = "ksef.zakupy_import";
    public const string Import = "ksef.zakup_importuj";
    public const string Pominiecie = "ksef.zakup_pomin";
}

internal sealed class ImportKsefMetadataProvider(ZakupSlownikiKontekst slowniki) : IFieldMetadataProvider<ImportKsefUstawienia>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ImportKsefUstawienia> context) =>
    [
        new("automatyczny", FieldTypes.Boolean, "ksef.pole.import_automatyczny", 10),
        new("interwalMinut", FieldTypes.WholeNumber, "ksef.pole.import_interwal", 20, Required: true, Min: ImportKsef.MinInterwal, Max: ImportKsef.MaksInterwal),
        new("odDnia", FieldTypes.Date, "ksef.pole.import_od_dnia", 30, Required: true),
        new("domyslnaKategoria", FieldTypes.Enum, "ksef.pole.import_kategoria", 40, Options: slowniki.Kategorie),
    ];
}

internal sealed class ImportFakturyKsefMetadataProvider(ZakupSlownikiKontekst slowniki) : IFieldMetadataProvider<ImportFakturyKsefDane>
{
    public const string Przyczyna = "przyczynaKorekty";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ImportFakturyKsefDane> context) =>
    [
        new("kategoria", FieldTypes.Enum, "ksef.pole.zakup_kategoria", 10, Required: true, Options: slowniki.Kategorie),
        new(Przyczyna, FieldTypes.Enum, "ksef.pole.zakup_przyczyna_korekty", 20, Options: slowniki.PrzyczynyKorekt),
    ];
}

internal sealed class PominFaktureKsefMetadataProvider : IFieldMetadataProvider<PominFaktureKsefDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PominFaktureKsefDane> context) =>
        [new("powod", FieldTypes.Textarea, "ksef.pole.zakup_powod", 10, Required: true, MaxLength: FakturaZakupuKsef.MaksPowodu)];
}

internal sealed class ZakupyKsefListMetadataProvider : IListMetadataProvider<FakturaZakupuKsefDto>
{
    public ListMetadata Get(ActionContext permissions)
    {
        IReadOnlyList<FieldOption> stany = [.. Enum.GetValues<StatusFakturyZakupuKsef>().Select(s => new FieldOption(s.ToString(), $"ksef.zakup_stan.{s}"))];
        IReadOnlyList<FieldOption> srodowiska = [.. Enum.GetValues<SrodowiskoKsef>().Select(s => new FieldOption(s.ToString(), $"ksef.srodowisko.{s}"))];
        return new ListMetadata(
            [
                new("numerFaktury", "ksef.kolumna.numer_faktury", FieldTypes.Text, 10),
                new("status", "ksef.kolumna.status", FieldTypes.Enum, 20, Options: stany),
                new("sprzedawcaNazwa", "ksef.kolumna.sprzedawca", FieldTypes.Text, 30),
                new("sprzedawcaNip", "ksef.kolumna.sprzedawca_nip", FieldTypes.Text, 40),
                new("dataWystawienia", "ksef.kolumna.data_wystawienia", FieldTypes.Date, 50),
                new("dataNadania", "ksef.kolumna.otrzymano", FieldTypes.Date, 60),
                new("brutto", "ksef.kolumna.brutto", FieldTypes.Money, 70),
                new("waluta", "ksef.kolumna.waluta", FieldTypes.Text, 80),
                new("numerKsef", "ksef.kolumna.numer_ksef", FieldTypes.Text, 90),
                new("statusPliku", "ksef.kolumna.plik", FieldTypes.Enum, 100, Options: [.. Enum.GetValues<StatusPlikuZakupuKsef>().Select(s => new FieldOption(s.ToString(), $"ksef.zakup_plik.{s}"))]),
                new("problem", "ksef.kolumna.blad", FieldTypes.Text, 110),
                new("srodowisko", "ksef.pole.srodowisko", FieldTypes.Enum, 120, Options: srodowiska),
            ],
            [
                new("status", "ksef.kolumna.status", FieldTypes.Enum, stany), new("fraza", "ksef.filtr.zakup_fraza", FieldTypes.Text), new("od", "ksef.filtr.otrzymano_od", FieldTypes.Date),
                new("do", "ksef.filtr.otrzymano_do", FieldTypes.Date), new("srodowisko", "ksef.pole.srodowisko", FieldTypes.Enum, srodowiska),
            ],
            []);
    }
}

internal sealed class ZakupyKsefUklad(FormMetadataCatalog katalog) : ListaUkladZasob<FakturaZakupuKsefDto>(katalog)
{
    public override string Klucz => KsefZakupyUklady.Lista;

    public override string Nazwa => "KSeF — faktury zakupu";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

internal sealed class ImportKsefUklad(FormMetadataCatalog katalog, ZakupSlownikiKontekst slowniki) : FormularzUkladZasob<ImportKsefUstawienia>(katalog)
{
    public override string Klucz => KsefZakupyUklady.Ustawienia;

    public override string Nazwa => "KSeF — ustawienia pobierania";

    public override string WymaganeUprawnienie => "ksef.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => slowniki.ZaladujAsync(null, [], null, cancellationToken);
}

internal sealed class ImportFakturyKsefUklad(FormMetadataCatalog katalog, ZakupSlownikiKontekst slowniki) : FormularzUkladZasob<ImportFakturyKsefDane>(katalog)
{
    public override string Klucz => KsefZakupyUklady.Import;

    public override string Nazwa => "KSeF — import faktury zakupu";

    public override string WymaganeUprawnienie => "ksef.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => slowniki.ZaladujAsync(null, [], null, cancellationToken);
}

internal sealed class PominFaktureKsefUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<PominFaktureKsefDane>(katalog)
{
    public override string Klucz => KsefZakupyUklady.Pominiecie;

    public override string Nazwa => "KSeF — pominięcie faktury zakupu";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

/// <summary>Formularze ekranu: ustawienia pobierania, import i pominięcie faktury, z układami oraz domyślną kategorią firmy.</summary>
public sealed record KsefZakupyMetadaneDto(
    IReadOnlyList<FieldMetadata> Ustawienia, UkladZastosowanyDto? UkladUstawien, IReadOnlyList<FieldMetadata> Import, UkladZastosowanyDto? UkladImportu,
    IReadOnlyList<FieldMetadata> Pominiecie, UkladZastosowanyDto? UkladPominiecia, string? DomyslnaKategoria);

/// <summary>Metadane formularzy; z <paramref name="Id"/> — dla konkretnej faktury (kategorie z jej dnia, przyczyna tylko przy korekcie).</summary>
[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record MetadaneZakupowKsef(Guid? Id = null) : IQuery<KsefZakupyMetadaneDto>, ITenantScoped;

internal sealed class MetadaneZakupowKsefHandler(
    IKsefRepository ksef, IKsefZakupyRepository zakupy, FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady, ZakupSlownikiKontekst slowniki)
    : IRequestHandler<MetadaneZakupowKsef, Result<KsefZakupyMetadaneDto>>
{
    public async Task<Result<KsefZakupyMetadaneDto>> Handle(MetadaneZakupowKsef request, CancellationToken cancellationToken)
    {
        FakturaZakupuKsef? f = null;
        if (request.Id is { } id && (f = await zakupy.FakturaAsync(new FakturaZakupuKsefId(id), cancellationToken).ConfigureAwait(false)) is null)
        {
            return KsefZakupySupport.NieIstnieje;
        }

        await slowniki.ZaladujAsync(f?.DataWystawienia, [], null, cancellationToken).ConfigureAwait(false);
        var c = new ActionContext((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
        var srodowisko = f?.Srodowisko ?? (await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false))?.Srodowisko;
        var import = srodowisko is { } s ? await zakupy.ImportAsync(s, cancellationToken).ConfigureAwait(false) : null;
        var (ustawienia, ukladUstawien) = await uklady.ZastosujFormularzAsync(
            KsefZakupyUklady.Ustawienia, katalog.Fields(new FormMetadataContext<ImportKsefUstawienia>(null, c)), cancellationToken).ConfigureAwait(false);
        IReadOnlyList<FieldMetadata> pola = katalog.Fields(new FormMetadataContext<ImportFakturyKsefDane>(null, c));
        if (f is not null)
        {
            pola = f.CzyKorekta
                ? [.. pola.Select(p => p.Name == ImportFakturyKsefMetadataProvider.Przyczyna ? p with { Required = true } : p)]
                : [.. pola.Where(p => p.Name != ImportFakturyKsefMetadataProvider.Przyczyna)];
        }

        var (importuj, ukladImportu) = await uklady.ZastosujFormularzAsync(KsefZakupyUklady.Import, pola, cancellationToken).ConfigureAwait(false);
        var (pomin, ukladPominiecia) = await uklady.ZastosujFormularzAsync(
            KsefZakupyUklady.Pominiecie, katalog.Fields(new FormMetadataContext<PominFaktureKsefDane>(null, c)), cancellationToken).ConfigureAwait(false);
        return new KsefZakupyMetadaneDto(ustawienia, ukladUstawien, importuj, ukladImportu, pomin, ukladPominiecia, import?.DomyslnaKategoria);
    }
}

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyZakupowKsef : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneListyZakupowKsefHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyZakupowKsef, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyZakupowKsef request, CancellationToken cancellationToken)
    {
        var c = new ActionContext((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
        return await uklady.ZastosujListeAsync(KsefZakupyUklady.Lista, katalog.List<FakturaZakupuKsefDto>(c), cancellationToken).ConfigureAwait(false);
    }
}
