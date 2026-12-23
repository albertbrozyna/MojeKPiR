using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Ue;

public static class VatUeUklady
{
    public const string Lista = "vat.ue.lista";
    public const string Formularz = "vat.ue";
}

internal sealed class InformacjaVatUeListMetadataProvider : IListMetadataProvider<InformacjaVatUeDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("miesiac", "vat.pole.miesiac", FieldTypes.Text, 10),
            new("status", "vat.pole.status", FieldTypes.Enum, 20, Options: [.. StatusyRozliczeniaVat.Wszystkie.Select(s => new FieldOption(s, $"vat.rozliczenie_status.{s}"))]),
            new("dostawy", "vat.pole.ue_dostawy", FieldTypes.Money, 30),
            new("nabycia", "vat.pole.ue_nabycia", FieldTypes.Money, 40),
            new("uslugi", "vat.pole.ue_uslugi", FieldTypes.Money, 50),
            new("termin", "vat.pole.ue_termin", FieldTypes.Date, 60),
        ],
        [new("rok", "vat.filtr.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class InformacjaVatUeFormularz : IFieldMetadataProvider<InformacjaVatUeDto>
{
    private const string Sumy = "vat.sekcja.ue_sumy";
    private const string Decyzje = "vat.sekcja.decyzje";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<InformacjaVatUeDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return
        [
            new("dostawy", FieldTypes.Money, "vat.pole.ue_dostawy", 10, Sumy, Editable: false),
            new("nabycia", FieldTypes.Money, "vat.pole.ue_nabycia", 20, Sumy, Editable: false),
            new("uslugi", FieldTypes.Money, "vat.pole.ue_uslugi", 30, Sumy, Editable: false),
            new("termin", FieldTypes.Date, "vat.pole.ue_termin", 40, Sumy, Editable: false),
            new("uzasadnienie", FieldTypes.Text, "vat.pole.uzasadnienie", 50, Decyzje, MaxLength: ZapisVat.MaksymalnaDlugoscUzasadnienia, Editable: context.Permissions.Has("vat.zatwierdz")),
        ];
    }
}

internal sealed class VatUeListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<InformacjaVatUeDto>(katalog)
{
    public override string Klucz => VatUeUklady.Lista;

    public override string Nazwa => "Informacje VAT-UE — lista";

    public override string WymaganeUprawnienie => "vat.odczyt";
}

internal sealed class VatUeFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<InformacjaVatUeDto>(katalog)
{
    public override string Klucz => VatUeUklady.Formularz;

    public override string Nazwa => "Informacja VAT-UE — formularz";

    public override string WymaganeUprawnienie => "vat.odczyt";
}

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyVatUe : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzaVatUe : IQuery<VatMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneListyVatUeHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyVatUe, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyVatUe request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            VatUeUklady.Lista, catalog.List<InformacjaVatUeDto>(await VatMetadaneSupport.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
}

internal sealed class MetadaneFormularzaVatUeHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneFormularzaVatUe, Result<VatMetadaneFormularza>>
{
    public async Task<Result<VatMetadaneFormularza>> Handle(MetadaneFormularzaVatUe request, CancellationToken cancellationToken)
    {
        var context = await VatMetadaneSupport.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false);
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            VatUeUklady.Formularz, catalog.Fields(new FormMetadataContext<InformacjaVatUeDto>(null, context)), cancellationToken).ConfigureAwait(false);
        return new VatMetadaneFormularza(pola, uklad);
    }
}

internal sealed class VatUeNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items => [new("vat-ue", "VAT-UE", "/vat/ue", "public", "vat.odczyt", 23, "VAT")];
}
