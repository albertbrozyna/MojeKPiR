using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.SrodkiTrwale;

/// <summary>Zasoby układów interfejsu ewidencji środków trwałych (ADR-062/072): lista, karta i formularze operacji.</summary>
public static class SrodkiTrwaleUklady
{
    public const string Lista = "st.lista";
    public const string Karta = "st.karta";
    public const string Zwiekszenie = "st.zwiekszenie";
    public const string Zbycie = "st.zbycie";
    public const string Naliczenie = "st.naliczenie";
    public const string DaneEwidencji = "st.dane_ewidencji";
}

public sealed record ZwiekszenieWartosciDto(DateOnly Data, decimal Kwota, string? Opis);

public sealed record ZbycieSrodkaDto(DateOnly Data, string? Opis, PrzyczynaWykresleniaSrodka? Przyczyna = null, string? NumerKsef = null);

public sealed record NaliczenieOdpisowDto(int Rok, int Miesiac);

/// <summary>Metody amortyzacji obowiązujące w dniu budowania metadanych — z danych reguł; ładowane przed synchronicznymi dostawcami metadanych.</summary>
public sealed class SrodkiTrwaleKontekst(IRuleSetResolver reguly, TimeProvider time)
{
    public IReadOnlyList<MetodaAmortyzacji> Metody { get; private set; } = [];

    public DateOnly NaDzien { get; private set; }

    public async Task<Result> ZaladujAsync(DateOnly? naDzien, CancellationToken cancellationToken)
    {
        NaDzien = naDzien ?? SrodkiTrwaleSupport.Dzis(time);
        var slowniki = await SrodkiTrwaleSupport.SlownikiAsync(reguly, NaDzien, cancellationToken).ConfigureAwait(false);
        Metody = slowniki.IsSuccess ? slowniki.Value.Metody : [];
        return slowniki.IsSuccess ? Result.Success() : slowniki.Error;
    }
}

/// <summary>Pola karty (art. 22n) — nazwy zgodne z <see cref="DaneSrodkaTrwalegoDto"/>; warunki widoczności z flag metod (dane reguł).</summary>
internal sealed class KartaSrodkaMetadataProvider(SrodkiTrwaleKontekst kontekst) : IFieldMetadataProvider<DaneSrodkaTrwalegoDto>
{
    private const string Ogolne = "st.sekcja.ogolne";
    private const string Amortyzacja = "st.sekcja.amortyzacja";
    private const string Otwarcie = "st.sekcja.otwarcie";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DaneSrodkaTrwalegoDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("srodki-trwale.edycja");
        var metody = kontekst.Metody;
        IReadOnlyList<string> Kody(Func<MetodaAmortyzacji, bool> warunek) => [.. metody.Where(warunek).Select(m => m.Kod)];
        var zWykazu = new FieldCondition("metoda", "in", Kody(m => m.StawkaZWykazu));
        var zWariantem = new FieldCondition("metoda", "in", Kody(m => m.Warianty is { Count: > 0 }));
        var indywidualna = new FieldCondition("metoda", "in", Kody(m => m.Warianty?.Any(w => w.StalaStawkaProc is null) == true));
        var jednorazowa = new FieldCondition("metoda", "in", Kody(m => m.Algorytm == AlgorytmAmortyzacji.Jednorazowy));
        var okresowa = new FieldCondition("metoda", "in", Kody(m => m.Algorytm != AlgorytmAmortyzacji.Jednorazowy));
        var srodekTrwaly = new FieldCondition("rodzaj", "eq", [nameof(RodzajSrodkaTrwalego.SrodekTrwaly)]);
        return
        [
            new("rodzaj", FieldTypes.Enum, "st.pole.rodzaj", 10, Ogolne, Required: true, Editable: e, HasDefault: true,
                Options: [new(nameof(RodzajSrodkaTrwalego.SrodekTrwaly), "st.rodzaj.srodek_trwaly"), new(nameof(RodzajSrodkaTrwalego.Wnip), "st.rodzaj.wnip")]),
            new("numerInwentarzowy", FieldTypes.Text, "st.pole.numer_inwentarzowy", 20, Ogolne, Required: true, MaxLength: SrodekTrwaly.MaksymalnaDlugoscNumeru, Editable: e),
            new("nazwa", FieldTypes.Text, "st.pole.nazwa", 30, Ogolne, Required: true, MaxLength: SrodekTrwaly.MaksymalnaDlugoscNazwy, Editable: e),
            new("symbolKst", "slownik", "st.pole.symbol_kst", 40, Ogolne, LookupSource: KstSlownikZrodlo.Kod, Editable: e, VisibleWhen: srodekTrwaly, RequiredWhen: srodekTrwaly),
            new("dataNabycia", FieldTypes.Date, "st.pole.data_nabycia", 50, Ogolne, Required: true, Editable: e),
            new("dataPrzyjecia", FieldTypes.Date, "st.pole.data_przyjecia", 60, Ogolne, Required: true, Editable: e),
            new("dataWprowadzenia", FieldTypes.Date, "st.pole.data_wprowadzenia", 70, Ogolne, Required: true, Editable: e),
            new("wartoscPoczatkowa", FieldTypes.Money, "st.pole.wartosc_poczatkowa", 80, Ogolne, Required: true, Min: 0.01m, Max: SrodekTrwaly.MaksymalnaKwota, Editable: e),
            new("dowodNabycia", FieldTypes.Text, "st.pole.dowod_nabycia", 90, Ogolne, MaxLength: SrodekTrwaly.MaksymalnaDlugoscDowodu, Editable: e),
            new("sposobNabycia", FieldTypes.Enum, "st.pole.sposob_nabycia", 95, Ogolne, Editable: e, Options: OpcjeEwidencji.SposobyNabycia),
            new("metoda", FieldTypes.Enum, "st.pole.metoda", 100, Amortyzacja, Required: true, Editable: e, Options: [.. metody.Select(m => new FieldOption(m.Kod, $"st.metoda.{m.Kod}"))]),
            new("wariant", FieldTypes.Enum, "st.pole.wariant", 110, Amortyzacja, Editable: e, VisibleWhen: zWariantem, RequiredWhen: zWariantem,
                Options: [.. metody.SelectMany(m => m.Warianty ?? []).Select(w => w.Kod).Distinct(StringComparer.Ordinal).Select(k => new FieldOption(k, $"st.wariant.{k}"))]),
            new("stawkaWykazuProc", FieldTypes.DecimalNumber, "st.pole.stawka_wykazu", 120, Amortyzacja, Min: 0m, Max: 100m, Editable: e, VisibleWhen: zWykazu, RequiredWhen: zWykazu),
            new("wspolczynnik", FieldTypes.DecimalNumber, "st.pole.wspolczynnik", 130, Amortyzacja, Min: 0m, Max: SrodekTrwaly.MaksymalnyWspolczynnik, Editable: e, VisibleWhen: zWykazu, HasDefault: true),
            new("stawkaProc", FieldTypes.DecimalNumber, "st.pole.stawka_indywidualna", 140, Amortyzacja, Min: 0m, Max: 100m, Editable: e, VisibleWhen: indywidualna),
            new("okresOdpisow", FieldTypes.Enum, "st.pole.okres_odpisow", 150, Amortyzacja, Editable: e, HasDefault: true, VisibleWhen: okresowa,
                Options: [new(nameof(OkresOdpisow.Miesieczny), "st.okres.miesieczny"), new(nameof(OkresOdpisow.Kwartalny), "st.okres.kwartalny"), new(nameof(OkresOdpisow.Roczny), "st.okres.roczny")]),
            new("miesiacOdpisuJednorazowego", FieldTypes.Date, "st.pole.miesiac_odpisu_jednorazowego", 160, Amortyzacja, Editable: e, VisibleWhen: jednorazowa),
            new("otwarcieDo", FieldTypes.Date, "st.pole.otwarcie_do", 161, Otwarcie, Editable: e),
            new("otwarcieUmorzenie", FieldTypes.Money, "st.pole.otwarcie_umorzenie", 162, Otwarcie, Min: 0.01m, Max: SrodekTrwaly.MaksymalnaKwota, Editable: e),
            new("otwarcieWTymRoku", FieldTypes.Money, "st.pole.otwarcie_w_tym_roku", 163, Otwarcie, Min: 0m, Max: SrodekTrwaly.MaksymalnaKwota, Editable: e),
            new("otwarcieKoszt", FieldTypes.Money, "st.pole.otwarcie_koszt", 164, Otwarcie, Min: 0m, Max: SrodekTrwaly.MaksymalnaKwota, Editable: e),
            new("uwagi", FieldTypes.Textarea, "st.pole.uwagi", 170, Ogolne, MaxLength: SrodekTrwaly.MaksymalnaDlugoscUwag, Editable: e),
        ];
    }
}

internal sealed class ZwiekszenieMetadataProvider : IFieldMetadataProvider<ZwiekszenieWartosciDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ZwiekszenieWartosciDto> context) =>
    [
        new("data", FieldTypes.Date, "st.pole.data_zwiekszenia", 10, Required: true),
        new("kwota", FieldTypes.Money, "st.pole.kwota_zwiekszenia", 20, Required: true, Min: 0.01m, Max: SrodekTrwaly.MaksymalnaKwota),
        new("opis", FieldTypes.Text, "st.pole.opis_zwiekszenia", 30, Required: true, MaxLength: SrodekTrwaly.MaksymalnaDlugoscDowodu),
    ];
}

internal sealed class ZbycieMetadataProvider : IFieldMetadataProvider<ZbycieSrodkaDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ZbycieSrodkaDto> context) =>
    [
        new("data", FieldTypes.Date, "st.pole.data_zbycia", 10, Required: true),
        new("opis", FieldTypes.Text, "st.pole.opis_zbycia", 20, Required: true, MaxLength: SrodekTrwaly.MaksymalnaDlugoscDowodu),
        new("przyczyna", FieldTypes.Enum, "st.pole.przyczyna_wykreslenia", 30, Options: OpcjeEwidencji.PrzyczynyLikwidacji),
        new("numerKsef", FieldTypes.Text, "st.pole.numer_ksef_zbycia", 40, MaxLength: SrodekTrwaly.MaksymalnaDlugoscNumeruKsef),
    ];
}

internal sealed class NaliczenieMetadataProvider : IFieldMetadataProvider<NaliczenieOdpisowDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<NaliczenieOdpisowDto> context) =>
    [
        new("rok", FieldTypes.WholeNumber, "st.pole.rok", 10, Required: true, Min: 2000m, Max: 2200m),
        new("miesiac", FieldTypes.WholeNumber, "st.pole.miesiac", 20, Required: true, Min: 1m, Max: 12m),
    ];
}

/// <summary>Kolumny ewidencji środków (<c>GET /srodki-trwale</c>) — kolejność wg numeru inwentarzowego.</summary>
internal sealed class EwidencjaSrodkowListMetadataProvider : IListMetadataProvider<SrodekTrwalyPodsumowanieDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("numerInwentarzowy", "st.pole.numer_inwentarzowy", FieldTypes.Text, 10),
            new("nazwa", "st.pole.nazwa", FieldTypes.Text, 20),
            new("symbolKst", "st.pole.symbol_kst", FieldTypes.Text, 30),
            new("metodaEtykieta", "st.pole.metoda", FieldTypes.Text, 40),
            new("stawkaProc", "st.kolumna.stawka", FieldTypes.DecimalNumber, 50),
            new("dataWprowadzenia", "st.pole.data_wprowadzenia", FieldTypes.Date, 60),
            new("wartosc", "st.kolumna.wartosc", FieldTypes.Money, 70),
            new("umorzenie", "st.kolumna.umorzenie", FieldTypes.Money, 80),
            new("wartoscNetto", "st.kolumna.wartosc_netto", FieldTypes.Money, 90),
            new("status", "st.kolumna.status", FieldTypes.Enum, 100, Options:
            [
                new("Aktywny", "st.status.aktywny"), new("Zamortyzowany", "st.status.zamortyzowany"),
                new("Zlikwidowany", "st.status.zlikwidowany"), new("Sprzedany", "st.status.sprzedany"),
            ]),
        ],
        [new("status", "st.kolumna.status", FieldTypes.Enum)],
        []);
}

internal sealed class KartaSrodkaUklad(FormMetadataCatalog katalog, SrodkiTrwaleKontekst kontekst, ICustomFieldsService poleWlasne)
    : FormularzUkladZasob<DaneSrodkaTrwalegoDto>(katalog)
{
    public override string Klucz => SrodkiTrwaleUklady.Karta;

    public override string Nazwa => "Środek trwały — karta";

    public override string WymaganeUprawnienie => "srodki-trwale.odczyt";

    protected override async Task PrzygotujAsync(CancellationToken cancellationToken)
    {
        await kontekst.ZaladujAsync(null, cancellationToken).ConfigureAwait(false);
        await poleWlasne.PreloadAsync(SrodekTrwalyPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class ZwiekszenieUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<ZwiekszenieWartosciDto>(katalog)
{
    public override string Klucz => SrodkiTrwaleUklady.Zwiekszenie;

    public override string Nazwa => "Środek trwały — zwiększenie wartości";

    public override string WymaganeUprawnienie => "srodki-trwale.odczyt";
}

internal sealed class ZbycieUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<ZbycieSrodkaDto>(katalog)
{
    public override string Klucz => SrodkiTrwaleUklady.Zbycie;

    public override string Nazwa => "Środek trwały — likwidacja / sprzedaż";

    public override string WymaganeUprawnienie => "srodki-trwale.odczyt";
}

internal sealed class NaliczenieUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<NaliczenieOdpisowDto>(katalog)
{
    public override string Klucz => SrodkiTrwaleUklady.Naliczenie;

    public override string Nazwa => "Środki trwałe — naliczenie odpisów";

    public override string WymaganeUprawnienie => "srodki-trwale.odczyt";
}

internal sealed class EwidencjaSrodkowUklad(FormMetadataCatalog katalog, ICustomFieldsService poleWlasne) : ListaUkladZasob<SrodekTrwalyPodsumowanieDto>(katalog)
{
    public override string Klucz => SrodkiTrwaleUklady.Lista;

    public override string Nazwa => "Środki trwałe — ewidencja";

    public override string WymaganeUprawnienie => "srodki-trwale.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => poleWlasne.PreloadAsync(SrodekTrwalyPolaWlasne.EntityType, cancellationToken);
}

public sealed record SrodkiTrwaleMetadaneFormularza(
    DateOnly NaDzien,
    IReadOnlyList<FieldMetadata> Pola,
    UkladZastosowanyDto? Uklad,
    IReadOnlyList<FieldMetadata> PolaZwiekszenia,
    UkladZastosowanyDto? UkladZwiekszenia,
    IReadOnlyList<FieldMetadata> PolaZbycia,
    UkladZastosowanyDto? UkladZbycia,
    IReadOnlyList<FieldMetadata> PolaNaliczenia,
    UkladZastosowanyDto? UkladNaliczenia,
    IReadOnlyList<FieldMetadata> PolaDanychEwidencji,
    UkladZastosowanyDto? UkladDanychEwidencji);

[RequiresPermission("srodki-trwale.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzaSrodkaTrwalego(DateOnly? NaDzien) : IQuery<SrodkiTrwaleMetadaneFormularza>, ITenantScoped;

[RequiresPermission("srodki-trwale.odczyt")]
[AllowApiKey]
public sealed record MetadaneEwidencjiSrodkowTrwalych : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneFormularzaSrodkaTrwalegoHandler(
    SrodkiTrwaleKontekst kontekst, FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady, ICustomFieldsService poleWlasne)
    : IRequestHandler<MetadaneFormularzaSrodkaTrwalego, Result<SrodkiTrwaleMetadaneFormularza>>
{
    public async Task<Result<SrodkiTrwaleMetadaneFormularza>> Handle(MetadaneFormularzaSrodkaTrwalego request, CancellationToken cancellationToken)
    {
        var zaladowano = await kontekst.ZaladujAsync(request.NaDzien, cancellationToken).ConfigureAwait(false);
        if (zaladowano.IsFailure)
        {
            return zaladowano.Error;
        }

        await poleWlasne.PreloadAsync(SrodekTrwalyPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var c = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            SrodkiTrwaleUklady.Karta, katalog.Fields(new FormMetadataContext<DaneSrodkaTrwalegoDto>(null, c)), cancellationToken).ConfigureAwait(false);
        var (pz, uz) = await uklady.ZastosujFormularzAsync(
            SrodkiTrwaleUklady.Zwiekszenie, katalog.Fields(new FormMetadataContext<ZwiekszenieWartosciDto>(null, c)), cancellationToken).ConfigureAwait(false);
        var (pb, ub) = await uklady.ZastosujFormularzAsync(
            SrodkiTrwaleUklady.Zbycie, katalog.Fields(new FormMetadataContext<ZbycieSrodkaDto>(null, c)), cancellationToken).ConfigureAwait(false);
        var (pn, un) = await uklady.ZastosujFormularzAsync(
            SrodkiTrwaleUklady.Naliczenie, katalog.Fields(new FormMetadataContext<NaliczenieOdpisowDto>(null, c)), cancellationToken).ConfigureAwait(false);
        var (pd, ud) = await uklady.ZastosujFormularzAsync(
            SrodkiTrwaleUklady.DaneEwidencji, katalog.Fields(new FormMetadataContext<DaneEwidencjiSrodkaDto>(null, c)), cancellationToken).ConfigureAwait(false);
        return new SrodkiTrwaleMetadaneFormularza(kontekst.NaDzien, pola, uklad, pz, uz, pb, ub, pn, un, pd, ud);
    }
}

internal sealed class MetadaneEwidencjiSrodkowTrwalychHandler(
    FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady, ICustomFieldsService poleWlasne)
    : IRequestHandler<MetadaneEwidencjiSrodkowTrwalych, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneEwidencjiSrodkowTrwalych request, CancellationToken cancellationToken)
    {
        await poleWlasne.PreloadAsync(SrodekTrwalyPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return await uklady.ZastosujListeAsync(
            SrodkiTrwaleUklady.Lista, katalog.List<SrodekTrwalyPodsumowanieDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>())), cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Akcje karty wg stanu: przed pierwszym odpisem — edycja i usunięcie; niezbyty — zwiększenie wartości, likwidacja, sprzedaż; zawsze — plan.</summary>
internal sealed class SrodekTrwalyActionProvider : IActionProvider<SrodekTrwalyDto>
{
    public IEnumerable<ActionDefinition> GetActions(SrodekTrwalyDto s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var baza = $"/api/v1/srodki-trwale/{s.Id}";
        var zbyty = s.Status is nameof(StatusSrodkaTrwalego.Zlikwidowany) or nameof(StatusSrodkaTrwalego.Sprzedany) ? "st.zbyty" : null;
        var poOdpisach = s.Odpisy.Count > 0 || s.Zmiany.Count > 0 ? "st.po_pierwszym_odpisie" : zbyty;
        yield return new ActionDefinition(new ResourceAction("plan", "st.akcja.plan", "GET", $"{baza}/plan"), "srodki-trwale.odczyt");
        yield return new ActionDefinition(new ResourceAction("edytuj", "st.akcja.edytuj", "PUT", baza), "srodki-trwale.edycja", poOdpisach);
        yield return new ActionDefinition(new ResourceAction("usun", "st.akcja.usun", "DELETE", baza, Confirm: "st.akcja.usun_potwierdz"), "srodki-trwale.edycja", poOdpisach);
        yield return new ActionDefinition(new ResourceAction("zwieksz-wartosc", "st.akcja.zwieksz_wartosc", "POST", $"{baza}/zwieksz-wartosc"), "srodki-trwale.edycja", zbyty);
        yield return new ActionDefinition(new ResourceAction("likwidacja", "st.akcja.likwidacja", "POST", $"{baza}/likwidacja", Confirm: "st.akcja.likwidacja_potwierdz"), "srodki-trwale.edycja", zbyty);
        yield return new ActionDefinition(new ResourceAction("sprzedaz", "st.akcja.sprzedaz", "POST", $"{baza}/sprzedaz", Confirm: "st.akcja.sprzedaz_potwierdz"), "srodki-trwale.edycja", zbyty);
        var sprzedany = s.Status == nameof(StatusSrodkaTrwalego.Sprzedany);
        yield return new ActionDefinition(
            new ResourceAction("koszt-zbycia", "st.akcja.koszt_zbycia", "POST", $"{baza}/koszt-zbycia", Confirm: sprzedany ? "st.akcja.koszt_sprzedazy_potwierdz" : "st.akcja.koszt_straty_potwierdz"),
            "srodki-trwale.edycja", zbyty is null ? "st.nie_zbyty" : s.WartoscNetto == 0m ? "st.zbycie_zamortyzowany" : null);
        yield return new ActionDefinition(new ResourceAction("dane-ewidencji", "st.akcja.dane_ewidencji", "PUT", $"{baza}/dane-ewidencji"), "srodki-trwale.edycja");
    }
}

internal sealed class SrodekTrwalyActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        SrodkiTrwaleSupport.TypZasobu, "Środek trwały", typeof(SrodekTrwalyDto), r => ((SrodekTrwalyDto)r).Id.ToString(),
        [
            new ActionDescriptor("plan", "Plan amortyzacji", "srodki-trwale.odczyt"),
            new ActionDescriptor("edytuj", "Edytuj", "srodki-trwale.edycja"),
            new ActionDescriptor("usun", "Usuń", "srodki-trwale.edycja"),
            new ActionDescriptor("zwieksz-wartosc", "Zwiększ wartość", "srodki-trwale.edycja"),
            new ActionDescriptor("likwidacja", "Likwidacja", "srodki-trwale.edycja"),
            new ActionDescriptor("sprzedaz", "Sprzedaż", "srodki-trwale.edycja"),
            new ActionDescriptor("koszt-zbycia", "Ujmij niezamortyzowaną wartość w kosztach", "srodki-trwale.edycja"),
            new ActionDescriptor("dane-ewidencji", "Dane do JPK_ST", "srodki-trwale.edycja"),
        ]);
}

/// <summary>Pozycje menu: ewidencja środków trwałych i plan amortyzacji (grupa „Księgowość”).</summary>
internal sealed class SrodkiTrwaleNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("srodki-trwale", "Środki trwałe i WNiP", "/srodki-trwale", "precision_manufacturing", "srodki-trwale.odczyt", 14, "Księgowość"),
        new("srodki-trwale-plan", "Plan amortyzacji", "/srodki-trwale/plan", "trending_down", "srodki-trwale.odczyt", 15, "Księgowość"),
    ];
}
