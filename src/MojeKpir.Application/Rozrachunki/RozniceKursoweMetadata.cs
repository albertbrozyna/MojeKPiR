using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

internal sealed class RoznicaKursowaListMetadataProvider : IListMetadataProvider<RoznicaKursowaDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("data", "platnosc.pole.data", FieldTypes.Date, 10, Sortable: true, SortKey: "data"),
            new("numer", "rozrachunek.pole.numer", FieldTypes.Text, 20),
            new("rodzaj", "roznica_kursowa.pole.rodzaj", FieldTypes.Enum, 30, Options: RozrachunkiPola.Opcje<RodzajRoznicyKursowej>("roznica_kursowa.rodzaj")),
            new("kwota", "roznica_kursowa.pole.kwota", FieldTypes.Money, 40),
            new("kwotaWaluty", "roznica_kursowa.pole.kwota_waluty", FieldTypes.Money, 50),
            new("waluta", "rozrachunek.pole.waluta", FieldTypes.Text, 60),
            new("kursDokumentu", "roznica_kursowa.pole.kurs_dokumentu", FieldTypes.DecimalNumber, 70),
            new("kursZaplaty", "roznica_kursowa.pole.kurs_zaplaty", FieldTypes.DecimalNumber, 80),
            new("tabelaNbp", "roznica_kursowa.pole.tabela_nbp", FieldTypes.Text, 90),
            new("kursDoWyjasnienia", "roznica_kursowa.pole.kurs_do_wyjasnienia", FieldTypes.Boolean, 100),
            new("cofnieta", "roznica_kursowa.pole.cofnieta", FieldTypes.Boolean, 110),
        ],
        [
            new("rodzaj", "roznica_kursowa.pole.rodzaj", FieldTypes.Enum, RozrachunkiPola.Opcje<RodzajRoznicyKursowej>("roznica_kursowa.rodzaj")),
            new("dataOd", "rozrachunek.filtr.od", FieldTypes.Date),
            new("dataDo", "rozrachunek.filtr.do", FieldTypes.Date),
        ],
        ["data"]);
}

internal sealed class RozniceKursoweListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<RoznicaKursowaDto>(katalog)
{
    public const string KluczUkladu = "rozrachunki.roznice_kursowe";

    public override string Klucz => KluczUkladu;

    public override string Nazwa => "Różnice kursowe — lista";

    public override string WymaganeUprawnienie => "rozrachunki.odczyt";
}

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyRoznicKursowych : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneListyRoznicKursowychHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyRoznicKursowych, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyRoznicKursowych request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            RozniceKursoweListaUklad.KluczUkladu, catalog.List<RoznicaKursowaDto>(await RozrachunkiPola.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
}

/// <summary>Zestawienie różnic kursowych z wyliczeniem — podstawa zapisów w księdze.</summary>
internal sealed class RozniceKursoweRaport(IRozniceKursoweRepository roznice, ITranslator translator) : IReportDefinition
{
    public string Code => "rozrachunki.roznice_kursowe";

    public string Name => translator.T("roznica_kursowa.raport.nazwa");

    public string Description => translator.T("roznica_kursowa.raport.opis");

    public string? RequiredPermission => "rozrachunki.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        new("od", translator.T("rozrachunek.filtr.od"), ReportParameterType.Date, Required: true), new("do", translator.T("rozrachunek.filtr.do"), ReportParameterType.Date, Required: true),
    ];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        var wiersze = await roznice.SzukajAsync(
            new KryteriaRoznicKursowych(parameters.Date("od"), parameters.Date("do"), null, null, null, Malejaco: false, 0, context.MaxRows), cancellationToken).ConfigureAwait(false);
        ReportColumn[] kolumny =
        [
            new("data", translator.T("platnosc.pole.data"), ReportColumnType.Date), new("numer", translator.T("rozrachunek.pole.numer"), ReportColumnType.Text),
            new("waluta", translator.T("rozrachunek.pole.waluta"), ReportColumnType.Text), new("kwotaWaluty", translator.T("roznica_kursowa.pole.kwota_waluty"), ReportColumnType.Money),
            new("kursDokumentu", translator.T("roznica_kursowa.pole.kurs_dokumentu"), ReportColumnType.Number),
            new("kursZaplaty", translator.T("roznica_kursowa.pole.kurs_zaplaty"), ReportColumnType.Number),
            new("tabelaNbp", translator.T("roznica_kursowa.pole.tabela_nbp"), ReportColumnType.Text),
            new("dodatnia", translator.T("roznica_kursowa.rodzaj.Dodatnia"), ReportColumnType.Money), new("ujemna", translator.T("roznica_kursowa.rodzaj.Ujemna"), ReportColumnType.Money),
        ];

        // Różnica wycofana przed zaksięgowaniem nie ma pary w księdze, więc nie wchodzi do zestawienia; odwrócona zostaje razem ze swoim zapisem przeciwnym.
        var odwrocone = wiersze.Where(r => r.CofaId is not null).Select(r => r.CofaId!.Value).ToHashSet();
        return new ReportResult(
            kolumny,
            [
                .. wiersze.Take(context.MaxRows).Where(r => !r.Cofnieta || odwrocone.Contains(r.Id.Value)).Select(r => (IReadOnlyList<object?>)
                [
                    r.Data, r.Numer, r.Waluta, r.KwotaWaluty, r.KursDokumentu, r.KursZaplaty, r.TabelaNbp,
                    r.Rodzaj == RodzajRoznicyKursowej.Dodatnia ? r.Kwota : null, r.Rodzaj == RodzajRoznicyKursowej.Ujemna ? r.Kwota : null,
                ]),
            ],
            wiersze.Count > context.MaxRows);
    }
}
