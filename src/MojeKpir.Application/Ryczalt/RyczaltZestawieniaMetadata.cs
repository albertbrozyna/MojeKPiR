using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ryczalt;

/// <summary>Kolumny ekranu miesięcy ewidencji — nazwy zgodne z <see cref="OkresEwidencjiDto"/>; przyciski operacji ekran dokłada na końcu wiersza.</summary>
internal sealed class MiesiaceEwidencjiListMetadataProvider : IListMetadataProvider<OkresEwidencjiDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("miesiac", "ryczalt.pole.miesiac", FieldTypes.Text, 10),
            new("zamkniety", "ryczalt.pole.stan", FieldTypes.Enum, 20, Options: [new("true", "ryczalt.stan.zamkniety"), new("false", "ryczalt.stan.otwarty")]),
            new("szkice", "ryczalt.pole.szkice", FieldTypes.WholeNumber, 30),
            new("zaksiegowane", "ryczalt.pole.zaksiegowane", FieldTypes.WholeNumber, 40),
            new("przychod", "ryczalt.pole.przychod_miesiaca", FieldTypes.Money, 50),
        ],
        [],
        []);
}

/// <summary>Pola rozliczenia rocznego — nazwy zgodne z <see cref="RozliczenieRoczneRyczaltuDto"/>; wyłącznie odczyt.</summary>
internal sealed class RozliczenieRoczneRyczaltuFormularz : IFieldMetadataProvider<RozliczenieRoczneRyczaltuDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<RozliczenieRoczneRyczaltuDto> context)
    {
        const string odliczenia = "ryczalt.sekcja.odliczenia";
        const string rozliczenie = "ryczalt.sekcja.rozliczenie";
        return
        [
            new("przychod", FieldTypes.Money, "ryczalt.pole.przychod_roku", 10, odliczenia, Editable: false),
            new("straty", FieldTypes.Money, "ryczalt.pole.straty", 20, odliczenia, Editable: false),
            new("skladkiSpoleczne", FieldTypes.Money, "ryczalt.pole.skladki_spoleczne", 30, odliczenia, Editable: false),
            new("skladkaZdrowotna", FieldTypes.Money, "ryczalt.pole.skladka_zdrowotna", 40, odliczenia, Editable: false),
            new("odliczenia", FieldTypes.Money, "ryczalt.pole.odliczenia", 50, odliczenia, Editable: false),
            new("podstawa", FieldTypes.Money, "ryczalt.pole.podstawa", 60, rozliczenie, Editable: false),
            new("podatek", FieldTypes.Money, "ryczalt.pole.podatek_roku", 70, rozliczenie, Editable: false),
            new("nalezne", FieldTypes.Money, "ryczalt.pole.nalezne", 80, rozliczenie, Editable: false),
            new("wplacono", FieldTypes.Money, "ryczalt.pole.wplacono", 90, rozliczenie, Editable: false),
            new("doZaplaty", FieldTypes.Money, "ryczalt.pole.doplata", 100, rozliczenie, Editable: false),
            new("nadplata", FieldTypes.Money, "ryczalt.pole.nadplata", 110, rozliczenie, Editable: false),
            new("termin", FieldTypes.Date, "ryczalt.pole.termin_zeznania", 120, rozliczenie, Editable: false),
        ];
    }
}

internal sealed class MiesiaceEwidencjiUklad(FormMetadataCatalog katalog) : ListaUkladZasob<OkresEwidencjiDto>(katalog)
{
    public override string Klucz => RyczaltUklady.Miesiace;

    public override string Nazwa => "Miesiące ewidencji przychodów — lista";

    public override string WymaganeUprawnienie => "ryczalt.odczyt";
}

internal sealed class RozliczenieRoczneRyczaltuUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<RozliczenieRoczneRyczaltuDto>(katalog)
{
    public override string Klucz => RyczaltUklady.Roczne;

    public override string Nazwa => "Ryczałt — rozliczenie roczne";

    public override string WymaganeUprawnienie => "ryczalt.odczyt";
}

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record MetadaneMiesiecyEwidencji : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record MetadaneRozliczeniaRocznegoRyczaltu : IQuery<RyczaltMetadaneFormularza>, ITenantScoped;

internal sealed class RyczaltZestawieniaMetadaneHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady) :
    IRequestHandler<MetadaneMiesiecyEwidencji, Result<ListMetadata>>,
    IRequestHandler<MetadaneRozliczeniaRocznegoRyczaltu, Result<RyczaltMetadaneFormularza>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneMiesiecyEwidencji request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            RyczaltUklady.Miesiace, catalog.List<OkresEwidencjiDto>(await UprawnieniaAsync(cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);

    public async Task<Result<RyczaltMetadaneFormularza>> Handle(MetadaneRozliczeniaRocznegoRyczaltu request, CancellationToken cancellationToken)
    {
        var context = new FormMetadataContext<RozliczenieRoczneRyczaltuDto>(null, await UprawnieniaAsync(cancellationToken).ConfigureAwait(false));
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(RyczaltUklady.Roczne, catalog.Fields(context), cancellationToken).ConfigureAwait(false);
        return new RyczaltMetadaneFormularza(pola, uklad);
    }

    private async Task<ActionContext> UprawnieniaAsync(CancellationToken ct) => new((await permissions.GetAsync(ct).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
}
