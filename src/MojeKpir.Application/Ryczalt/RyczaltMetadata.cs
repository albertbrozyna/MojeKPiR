using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ryczalt;

/// <summary>Zasoby układów interfejsu ryczałtu (ADR-062).</summary>
public static class RyczaltUklady
{
    public const string Ewidencja = "ryczalt.ewidencja.lista";
    public const string Wpis = "ryczalt.ewidencja.wpis";
    public const string Okresy = "ryczalt.okresy.lista";
    public const string Okres = "ryczalt.okres";
    public const string Miesiace = "ryczalt.miesiace.lista";
    public const string Roczne = "ryczalt.rozliczenie_roczne";
}

/// <summary>Stawki i kolumny wzoru obowiązujące w dniu budowania metadanych — z danych reguł.</summary>
public sealed class EwidencjaKontekst(StawkiRyczaltu stawki, IRuleSetResolver reguly, IBusinessCalendar kalendarz)
{
    public IReadOnlyList<StawkaRyczaltu> Stawki { get; private set; } = [];

    public IReadOnlyList<KolumnaEwidencji> Kolumny { get; private set; } = [];

    public async Task ZaladujAsync(DateOnly? naDzien, CancellationToken cancellationToken)
    {
        var dzien = naDzien ?? kalendarz.Today();
        Stawki = await stawki.StawkiAsync(dzien, cancellationToken).ConfigureAwait(false);
        var wzor = (await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false)).Get(RyczaltRuleKeys.Ewidencja);
        Kolumny = wzor.IsSuccess ? wzor.Value.Kolumny : [];
    }

    internal static string EtykietaKolumny(KolumnaEwidencji k) => $"ryczalt.kolumna.{StopyRyczaltu.Klucz(k.Stopa)}";
}

internal sealed class EwidencjaListMetadataProvider(EwidencjaKontekst kontekst) : IListMetadataProvider<WpisEwidencjiDto>
{
    private static readonly IReadOnlyList<FieldOption> Statusy = [new("Roboczy", "ryczalt.status.roboczy"), new("Zaksiegowany", "ryczalt.status.zaksiegowany")];

    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("lp", "ryczalt.pole.lp", FieldTypes.DecimalNumber, 10),
            new("dataWpisu", "ryczalt.pole.data_wpisu", FieldTypes.Date, 20),
            new("dataPrzychodu", "ryczalt.pole.data_przychodu", FieldTypes.Date, 30),
            new("numerKsef", "ryczalt.pole.numer_ksef", FieldTypes.Text, 40),
            new("numerDowodu", "ryczalt.pole.numer_dowodu", FieldTypes.Text, 50),
            new("identyfikatorKontrahenta", "ryczalt.pole.identyfikator_kontrahenta", FieldTypes.Text, 60),
            .. kontekst.Kolumny.Select((k, i) => new ColumnMetadata(
                $"kolumny.{StopyRyczaltu.Klucz(k.Stopa)}", EwidencjaKontekst.EtykietaKolumny(k), FieldTypes.Money, 70 + (i * 10))),
            new("razem", "ryczalt.pole.razem", FieldTypes.Money, 500),
            new("uwagi", "ryczalt.pole.uwagi", FieldTypes.Text, 510),
            new("status", "ryczalt.pole.status", FieldTypes.Enum, 520, Options: Statusy),
        ],
        [
            new("rok", "ryczalt.pole.rok", FieldTypes.DecimalNumber), new("miesiac", "ryczalt.pole.miesiac", FieldTypes.DecimalNumber),
            new("status", "ryczalt.pole.status", FieldTypes.Enum, Statusy),
        ],
        []);
}

internal sealed class WpisEwidencjiFormularz(EwidencjaKontekst kontekst) : IFieldMetadataProvider<WpisEwidencjiDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<WpisEwidencjiDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("ryczalt.edycja");
        const string dowod = "ryczalt.sekcja.dowod";
        const string kwoty = "ryczalt.sekcja.kwoty";
        var zFaktury = new FieldCondition("zbiorczy", "ne", ["true"]);
        return
        [
            new("dataPrzychodu", FieldTypes.Date, "ryczalt.pole.data_przychodu", 10, dowod, Required: true, Editable: e),
            new("numerDowodu", FieldTypes.Text, "ryczalt.pole.numer_dowodu", 20, dowod, Required: true, MaxLength: WpisEwidencji.MaksymalnaDlugoscNumeru, Editable: e),
            new("zbiorczy", FieldTypes.Boolean, "ryczalt.pole.zbiorczy", 30, dowod, Editable: e, HasDefault: true),
            new("numerKsef", FieldTypes.Text, "ryczalt.pole.numer_ksef", 40, dowod, MaxLength: WpisEwidencji.MaksymalnaDlugoscNumeruKsef, Editable: e, VisibleWhen: zFaktury),
            new("kodKraju", FieldTypes.Text, "ryczalt.pole.kod_kraju", 50, dowod, MaxLength: 2, Editable: e, VisibleWhen: zFaktury),
            new("identyfikatorKontrahenta", FieldTypes.Text, "ryczalt.pole.identyfikator_kontrahenta", 60, dowod, MaxLength: WpisEwidencji.MaksymalnaDlugoscIdentyfikatora, Editable: e, VisibleWhen: zFaktury),
            .. kontekst.Stawki.Select((s, i) => new FieldMetadata(
                $"kwoty.{s.Kod}", FieldTypes.Money, StawkiRyczaltu.Etykieta(s.Kod), 100 + (i * 10), kwoty, Editable: e)),
            new("uwagi", FieldTypes.Textarea, "ryczalt.pole.uwagi", 500, kwoty, MaxLength: WpisEwidencji.MaksymalnaDlugoscUwag, Editable: e),
        ];
    }
}

internal sealed class RyczaltOkresyListMetadataProvider : IListMetadataProvider<RyczaltOkresuDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("okres", "ryczalt.pole.okres", FieldTypes.Text, 10),
            new("status", "ryczalt.pole.status", FieldTypes.Enum, 20, Options: [.. StatusyZaliczekPit.Wszystkie.Select(s => new FieldOption(s, $"pit.status.{s}"))]),
            new("przychod", "ryczalt.pole.przychod", FieldTypes.Money, 30),
            new("podstawa", "ryczalt.pole.podstawa", FieldTypes.Money, 40),
            new("podatek", "ryczalt.pole.podatek", FieldTypes.Money, 50),
            new("ryczalt", "ryczalt.pole.ryczalt", FieldTypes.Money, 60),
            new("zaplacono", "ryczalt.pole.zaplacono", FieldTypes.Money, 70),
            new("doZaplaty", "ryczalt.pole.do_zaplaty", FieldTypes.Money, 80),
            new("termin", "ryczalt.pole.termin", FieldTypes.Date, 90),
        ],
        [new("rok", "ryczalt.pole.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class RyczaltOkresuFormularz : IFieldMetadataProvider<RyczaltOkresuDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<RyczaltOkresuDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        const string odliczenia = "ryczalt.sekcja.odliczenia";
        const string podatek = "ryczalt.sekcja.podatek";
        return
        [
            new("przychod", FieldTypes.Money, "ryczalt.pole.przychod", 10, odliczenia, Editable: false),
            new("straty", FieldTypes.Money, "ryczalt.pole.straty", 20, odliczenia, Editable: false),
            new("skladkiSpoleczne", FieldTypes.Money, "ryczalt.pole.skladki_spoleczne", 30, odliczenia, Editable: false),
            new("skladkaZdrowotna", FieldTypes.Money, "ryczalt.pole.skladka_zdrowotna", 40, odliczenia, Editable: false),
            new("odliczenia", FieldTypes.Money, "ryczalt.pole.odliczenia", 50, odliczenia, Editable: false),
            new("podstawa", FieldTypes.Money, "ryczalt.pole.podstawa", 60, podatek, Editable: false),
            new("podatek", FieldTypes.Money, "ryczalt.pole.podatek", 70, podatek, Editable: false),
            new("poprzednie", FieldTypes.Money, "ryczalt.pole.poprzednie", 80, podatek, Editable: false),
            new("ryczalt", FieldTypes.Money, "ryczalt.pole.ryczalt", 90, podatek, Editable: false),
            new("termin", FieldTypes.Date, "ryczalt.pole.termin", 100, podatek, Editable: false),
            new("zaplacono", FieldTypes.Money, "ryczalt.pole.zaplacono", 110, podatek, Editable: false),
            new("doZaplaty", FieldTypes.Money, "ryczalt.pole.do_zaplaty", 120, podatek, Editable: false),
            new("uzasadnienie", FieldTypes.Text, "ryczalt.pole.uzasadnienie", 130, podatek, MaxLength: RyczaltOkresu.MaksymalnaDlugoscUzasadnienia,
                Editable: context.Permissions.Has("ryczalt.zatwierdz")),
        ];
    }
}

internal sealed class EwidencjaListaUklad(FormMetadataCatalog katalog, EwidencjaKontekst kontekst) : ListaUkladZasob<WpisEwidencjiDto>(katalog)
{
    public override string Klucz => RyczaltUklady.Ewidencja;

    public override string Nazwa => "Ewidencja przychodów — lista";

    public override string WymaganeUprawnienie => "ryczalt.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => kontekst.ZaladujAsync(null, cancellationToken);
}

internal sealed class WpisEwidencjiUklad(FormMetadataCatalog katalog, EwidencjaKontekst kontekst) : FormularzUkladZasob<WpisEwidencjiDane>(katalog)
{
    public override string Klucz => RyczaltUklady.Wpis;

    public override string Nazwa => "Zapis ewidencji przychodów — formularz";

    public override string WymaganeUprawnienie => "ryczalt.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => kontekst.ZaladujAsync(null, cancellationToken);
}

internal sealed class RyczaltOkresyUklad(FormMetadataCatalog katalog) : ListaUkladZasob<RyczaltOkresuDto>(katalog)
{
    public override string Klucz => RyczaltUklady.Okresy;

    public override string Nazwa => "Ryczałt za okresy — lista";

    public override string WymaganeUprawnienie => "ryczalt.odczyt";
}

internal sealed class RyczaltOkresUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<RyczaltOkresuDto>(katalog)
{
    public override string Klucz => RyczaltUklady.Okres;

    public override string Nazwa => "Ryczałt za okres — formularz";

    public override string WymaganeUprawnienie => "ryczalt.odczyt";
}

public sealed record RyczaltMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyEwidencji(int? Rok) : IQuery<ListMetadata>, ITenantScoped;

/// <summary><paramref name="NaDzien"/> — dzień, z którego pochodzi lista stawek; domyślnie dziś.</summary>
[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record MetadaneWpisuEwidencji(DateOnly? NaDzien) : IQuery<RyczaltMetadaneFormularza>, ITenantScoped;

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyRyczaltu : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record MetadaneRyczaltu : IQuery<RyczaltMetadaneFormularza>, ITenantScoped;

internal sealed class RyczaltMetadaneHandler(
    ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady, EwidencjaKontekst kontekst, IBusinessCalendar kalendarz) :
    IRequestHandler<MetadaneListyEwidencji, Result<ListMetadata>>,
    IRequestHandler<MetadaneWpisuEwidencji, Result<RyczaltMetadaneFormularza>>,
    IRequestHandler<MetadaneListyRyczaltu, Result<ListMetadata>>,
    IRequestHandler<MetadaneRyczaltu, Result<RyczaltMetadaneFormularza>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyEwidencji request, CancellationToken cancellationToken)
    {
        await kontekst.ZaladujAsync(request.Rok is >= 2000 and <= 2200 && request.Rok != kalendarz.Today().Year ? new DateOnly(request.Rok.Value, 12, 31) : null, cancellationToken).ConfigureAwait(false);
        return await ListaAsync<WpisEwidencjiDto>(RyczaltUklady.Ewidencja, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RyczaltMetadaneFormularza>> Handle(MetadaneWpisuEwidencji request, CancellationToken cancellationToken)
    {
        await kontekst.ZaladujAsync(request.NaDzien, cancellationToken).ConfigureAwait(false);
        return await FormularzAsync<WpisEwidencjiDane>(RyczaltUklady.Wpis, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<ListMetadata>> Handle(MetadaneListyRyczaltu request, CancellationToken cancellationToken) => ListaAsync<RyczaltOkresuDto>(RyczaltUklady.Okresy, cancellationToken);

    public Task<Result<RyczaltMetadaneFormularza>> Handle(MetadaneRyczaltu request, CancellationToken cancellationToken) => FormularzAsync<RyczaltOkresuDto>(RyczaltUklady.Okres, cancellationToken);

    private async Task<Result<ListMetadata>> ListaAsync<T>(string uklad, CancellationToken ct)
        where T : class =>
        await uklady.ZastosujListeAsync(uklad, catalog.List<T>(await UprawnieniaAsync(ct).ConfigureAwait(false)), ct).ConfigureAwait(false);

    private async Task<Result<RyczaltMetadaneFormularza>> FormularzAsync<T>(string klucz, CancellationToken ct)
        where T : class
    {
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            klucz, catalog.Fields(new FormMetadataContext<T>(null, await UprawnieniaAsync(ct).ConfigureAwait(false))), ct).ConfigureAwait(false);
        return new RyczaltMetadaneFormularza(pola, uklad);
    }

    private async Task<ActionContext> UprawnieniaAsync(CancellationToken ct) => new((await permissions.GetAsync(ct).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
}
