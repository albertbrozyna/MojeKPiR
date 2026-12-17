using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir;

/// <summary>Zasoby układów interfejsu ewidencji towarzyszących księdze (ADR-062, ADR-070).</summary>
public static class KpirEwidencjeUklady
{
    public const string Lista = "kpir.ewidencje.lista";
    public const string Formularz = "kpir.ewidencja.formularz";
    public const string Pozycja = "kpir.ewidencja.pozycja";
    public const string FakturyLista = "kpir.faktury_kasowe.lista";
    public const string Faktura = "kpir.faktura_kasowa.formularz";
    public const string Uregulowanie = "kpir.faktura_kasowa.uregulowanie";
    public const string MetodaKasowa = "kpir.metoda_kasowa.formularz";
}

/// <summary>Rodzaje pozycji ewidencji obowiązujące w dniu budowania metadanych — z danych reguł (słownik pola „rodzaj” i warunki wymaganych pól).</summary>
public sealed class KpirEwidencjeKontekst(IRuleSetResolver reguly, TimeProvider time)
{
    public IReadOnlyList<RodzajPozycjiEwidencjiSprzedazy> Rodzaje { get; private set; } = [];

    public DateOnly NaDzien { get; private set; }

    public async Task<Result> ZaladujAsync(DateOnly? naDzien, CancellationToken cancellationToken)
    {
        NaDzien = KpirDaty.Dzien(naDzien, time);
        var rodzaje = await EwidencjeSprzedazySupport.RodzajeAsync(reguly, NaDzien, cancellationToken).ConfigureAwait(false);
        Rodzaje = rodzaje.IsSuccess ? rodzaje.Value : [];
        return rodzaje.IsSuccess ? Result.Success() : rodzaje.Error;
    }
}

internal static class EwidencjeOpcje
{
    public static readonly IReadOnlyList<FieldOption> RodzajeEwidencji =
    [
        new(nameof(RodzajEwidencjiSprzedazy.ZestawienieSprzedazy), "kpir.ewidencja.rodzaj.zestawienie_sprzedazy"),
        new(nameof(RodzajEwidencjiSprzedazy.KasaRejestrujaca), "kpir.ewidencja.rodzaj.kasa_rejestrujaca"),
    ];
}

internal sealed class EwidencjaSprzedazyFormularzMetadataProvider : IFieldMetadataProvider<DaneEwidencjiSprzedazyDto>
{
    private const string Sekcja = "kpir.ewidencja.sekcja.naglowek";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DaneEwidencjiSprzedazyDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("kpir.ewidencje");
        return
        [
            new("rodzaj", FieldTypes.Enum, "kpir.ewidencja.pole.rodzaj", 10, Sekcja, Required: true, Options: EwidencjeOpcje.RodzajeEwidencji, Editable: e),
            new("rok", FieldTypes.DecimalNumber, "kpir.ewidencja.pole.rok", 20, Sekcja, Required: true, Min: 2000m, Max: 2200m, Editable: e),
            new("miesiac", FieldTypes.DecimalNumber, "kpir.ewidencja.pole.miesiac", 30, Sekcja, Required: true, Min: 1m, Max: 12m, Editable: e),
            new("uwagi", FieldTypes.Textarea, "kpir.ewidencja.pole.uwagi", 40, Sekcja, MaxLength: EwidencjaSprzedazyKpir.MaksymalnaDlugoscUwag, Editable: e),
        ];
    }
}

/// <summary>Pola pozycji (§ 12 ust. 5, § 17 ust. 1): numer, oznaczenie raportu i przyczyna widoczne/wymagane wg flag rodzajów z danych reguł.</summary>
internal sealed class PozycjaEwidencjiFormularzMetadataProvider(KpirEwidencjeKontekst kontekst) : IFieldMetadataProvider<DanePozycjiEwidencjiSprzedazyDto>
{
    private const string Sekcja = "kpir.ewidencja.sekcja.pozycja";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DanePozycjiEwidencjiSprzedazyDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("kpir.ewidencje");
        FieldCondition? Gdy(Func<RodzajPozycjiEwidencjiSprzedazy, bool> warunek) =>
            kontekst.Rodzaje.Where(warunek).Select(r => r.Kod).ToList() is { Count: > 0 } kody ? new FieldCondition("rodzaj", "in", kody) : null;

        yield return new(
            "rodzaj", FieldTypes.Enum, "kpir.ewidencja.pole.rodzaj_pozycji", 10, Sekcja, Required: true,
            Options: [.. kontekst.Rodzaje.Select(r => new FieldOption(r.Kod, $"kpir.pozycja_ewidencji.{r.Kod}"))], Editable: e);
        yield return new("data", FieldTypes.Date, "kpir.ewidencja.pole.data", 20, Sekcja, Required: true, Editable: e);
        yield return new("kwota", FieldTypes.Money, "kpir.ewidencja.pole.kwota", 30, Sekcja, Required: true, Min: 0m, Editable: e);
        var numer = Gdy(r => r.WymagaNumeru);
        yield return new("numer", FieldTypes.Text, "kpir.ewidencja.pole.numer", 40, Sekcja, MaxLength: EwidencjaSprzedazyKpir.MaksymalnaDlugoscNumeru, Editable: e, RequiredWhen: numer);
        if (Gdy(r => r.WymagaOznaczeniaRaportu) is { } raport)
        {
            yield return new(
                "oznaczenieRaportu", FieldTypes.Text, "kpir.ewidencja.pole.oznaczenie_raportu", 50, Sekcja, MaxLength: EwidencjaSprzedazyKpir.MaksymalnaDlugoscNumeru, Editable: e,
                VisibleWhen: raport, RequiredWhen: raport);
        }

        if (Gdy(r => r.WymagaPrzyczyny) is { } przyczyna)
        {
            yield return new(
                "przyczyna", FieldTypes.Text, "kpir.ewidencja.pole.przyczyna", 60, Sekcja, MaxLength: EwidencjaSprzedazyKpir.MaksymalnaDlugoscPrzyczyny, Editable: e,
                VisibleWhen: przyczyna, RequiredWhen: przyczyna);
        }
    }
}

internal sealed class EwidencjeSprzedazyListMetadataProvider : IListMetadataProvider<EwidencjaSprzedazyPodsumowanieDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("okres", "kpir.ewidencja.pole.okres", FieldTypes.Text, 10),
            new("rodzaj", "kpir.ewidencja.pole.rodzaj", FieldTypes.Enum, 20, Options: EwidencjeOpcje.RodzajeEwidencji),
            new("liczbaPozycji", "kpir.ewidencja.kolumna.liczba_pozycji", FieldTypes.DecimalNumber, 30),
            new("suma", "kpir.ewidencja.kolumna.suma", FieldTypes.Money, 40),
            new("status", "kpir.ewidencja.kolumna.status", FieldTypes.Enum, 50,
                Options: [new("Otwarta", "kpir.ewidencja.status.otwarta"), new("Wpisana", "kpir.ewidencja.status.wpisana")]),
        ],
        [new("rok", "kpir.filtr.rok", FieldTypes.DecimalNumber), new("rodzaj", "kpir.ewidencja.pole.rodzaj", FieldTypes.Enum, EwidencjeOpcje.RodzajeEwidencji)],
        []);
}

internal sealed class FakturaKasowaFormularzMetadataProvider : IFieldMetadataProvider<DaneFakturyKasowejDto>
{
    private const string Sekcja = "kpir.faktura_kasowa.sekcja.faktura";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DaneFakturyKasowejDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("kpir.ewidencje");
        return
        [
            new("dataWystawienia", FieldTypes.Date, "kpir.faktura_kasowa.pole.data_wystawienia", 10, Sekcja, Required: true, Editable: e),
            new("numer", FieldTypes.Text, "kpir.faktura_kasowa.pole.numer", 20, Sekcja, Required: true, MaxLength: FakturaKasowaKpir.MaksymalnaDlugoscNumeru, Editable: e),
            new("kontrahent", FieldTypes.Text, "kpir.faktura_kasowa.pole.kontrahent", 30, Sekcja, MaxLength: FakturaKasowaKpir.MaksymalnaDlugoscKontrahenta, Editable: e),
            new("kwotaNaleznosci", FieldTypes.Money, "kpir.faktura_kasowa.pole.kwota_naleznosci", 40, Sekcja, Required: true, Min: 0m, Editable: e),
            new("uwagi", FieldTypes.Textarea, "kpir.faktura_kasowa.pole.uwagi", 50, Sekcja, MaxLength: MetodaKasowaKpir.MaksymalnaDlugoscUwag, Editable: e),
        ];
    }
}

internal sealed class UregulowanieFormularzMetadataProvider : IFieldMetadataProvider<UregulowanieFakturyKasowejDto>
{
    private const string Sekcja = "kpir.faktura_kasowa.sekcja.uregulowanie";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<UregulowanieFakturyKasowejDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("kpir.ewidencje");
        return
        [
            new("data", FieldTypes.Date, "kpir.faktura_kasowa.pole.data_uregulowania", 10, Sekcja, Required: true, Editable: e),
            new("kwota", FieldTypes.Money, "kpir.faktura_kasowa.pole.kwota_uregulowania", 20, Sekcja, Required: true, Min: 0m, Editable: e),
        ];
    }
}

internal sealed class MetodaKasowaFormularzMetadataProvider : IFieldMetadataProvider<DaneMetodyKasowejDto>
{
    private const string Sekcja = "kpir.metoda_kasowa.sekcja";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DaneMetodyKasowejDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("kpir.ewidencje");
        var nowe = new FieldCondition("kontynuacja", "ne", ["true"]);
        return
        [
            new("przychodPoprzedniegoRoku", FieldTypes.Money, "kpir.metoda_kasowa.pole.przychod_poprzedniego_roku", 10, Sekcja, Required: true, Min: 0m, Editable: e),
            new("kontynuacja", FieldTypes.Boolean, "kpir.metoda_kasowa.pole.kontynuacja", 20, Sekcja, Editable: e, HasDefault: true),
            new("dataOswiadczenia", FieldTypes.Date, "kpir.metoda_kasowa.pole.data_oswiadczenia", 30, Sekcja, Editable: e, VisibleWhen: nowe, RequiredWhen: nowe),
            new("rozpoczecieDzialalnosci", FieldTypes.Date, "kpir.metoda_kasowa.pole.rozpoczecie_dzialalnosci", 40, Sekcja, Editable: e, VisibleWhen: nowe),
            new("uwagi", FieldTypes.Textarea, "kpir.metoda_kasowa.pole.uwagi", 50, Sekcja, MaxLength: MetodaKasowaKpir.MaksymalnaDlugoscUwag, Editable: e),
        ];
    }
}

internal sealed class FakturyKasoweListMetadataProvider : IListMetadataProvider<FakturaKasowaDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("dataWystawienia", "kpir.faktura_kasowa.pole.data_wystawienia", FieldTypes.Date, 10),
            new("numer", "kpir.faktura_kasowa.pole.numer", FieldTypes.Text, 20),
            new("kontrahent", "kpir.faktura_kasowa.pole.kontrahent", FieldTypes.Text, 30),
            new("kwotaNaleznosci", "kpir.faktura_kasowa.pole.kwota_naleznosci", FieldTypes.Money, 40),
            new("uregulowano", "kpir.faktura_kasowa.kolumna.uregulowano", FieldTypes.Money, 50),
            new("dataUregulowania", "kpir.faktura_kasowa.kolumna.data_uregulowania", FieldTypes.Date, 60),
            new("terminPrzychodu", "kpir.faktura_kasowa.kolumna.termin_przychodu", FieldTypes.Date, 70),
            new("status", "kpir.faktura_kasowa.kolumna.status", FieldTypes.Enum, 80,
                Options:
                [
                    new("Nieuregulowana", "kpir.faktura_kasowa.status.nieuregulowana"),
                    new("CzesciowoUregulowana", "kpir.faktura_kasowa.status.czesciowo"),
                    new("Uregulowana", "kpir.faktura_kasowa.status.uregulowana"),
                ]),
        ],
        [new("rok", "kpir.filtr.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class EwidencjaSprzedazyFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<DaneEwidencjiSprzedazyDto>(katalog)
{
    public override string Klucz => KpirEwidencjeUklady.Formularz;

    public override string Nazwa => "Ewidencja sprzedaży — nagłówek";

    public override string WymaganeUprawnienie => "kpir.odczyt";
}

internal sealed class PozycjaEwidencjiFormularzUklad(FormMetadataCatalog katalog, KpirEwidencjeKontekst kontekst) : FormularzUkladZasob<DanePozycjiEwidencjiSprzedazyDto>(katalog)
{
    public override string Klucz => KpirEwidencjeUklady.Pozycja;

    public override string Nazwa => "Ewidencja sprzedaży — pozycja";

    public override string WymaganeUprawnienie => "kpir.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => kontekst.ZaladujAsync(null, cancellationToken);
}

internal sealed class EwidencjeSprzedazyListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<EwidencjaSprzedazyPodsumowanieDto>(katalog)
{
    public override string Klucz => KpirEwidencjeUklady.Lista;

    public override string Nazwa => "Ewidencje sprzedaży — lista";

    public override string WymaganeUprawnienie => "kpir.odczyt";
}

internal sealed class FakturaKasowaFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<DaneFakturyKasowejDto>(katalog)
{
    public override string Klucz => KpirEwidencjeUklady.Faktura;

    public override string Nazwa => "Faktura kasowa — formularz";

    public override string WymaganeUprawnienie => "kpir.odczyt";
}

internal sealed class UregulowanieFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<UregulowanieFakturyKasowejDto>(katalog)
{
    public override string Klucz => KpirEwidencjeUklady.Uregulowanie;

    public override string Nazwa => "Faktura kasowa — uregulowanie";

    public override string WymaganeUprawnienie => "kpir.odczyt";
}

internal sealed class MetodaKasowaFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<DaneMetodyKasowejDto>(katalog)
{
    public override string Klucz => KpirEwidencjeUklady.MetodaKasowa;

    public override string Nazwa => "Metoda kasowa PIT — formularz";

    public override string WymaganeUprawnienie => "kpir.odczyt";
}

internal sealed class FakturyKasoweListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<FakturaKasowaDto>(katalog)
{
    public override string Klucz => KpirEwidencjeUklady.FakturyLista;

    public override string Nazwa => "Faktury kasowe — lista";

    public override string WymaganeUprawnienie => "kpir.odczyt";
}

/// <summary>Metadane formularza ewidencji (nagłówek + pozycja) wg rodzajów pozycji na dzień, z układami.</summary>
public sealed record EwidencjaSprzedazyMetadaneFormularza(
    DateOnly NaDzien, IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad, IReadOnlyList<FieldMetadata> PolaPozycji, UkladZastosowanyDto? UkladPozycji);

/// <summary>Metadane ekranu faktur kasowych: formularz faktury, uregulowania i metody kasowej, z układami.</summary>
public sealed record FakturyKasoweMetadaneFormularza(
    IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad, IReadOnlyList<FieldMetadata> PolaUregulowania, UkladZastosowanyDto? UkladUregulowania,
    IReadOnlyList<FieldMetadata> PolaMetodyKasowej, UkladZastosowanyDto? UkladMetodyKasowej);

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzaEwidencjiSprzedazy(DateOnly? NaDzien) : IQuery<EwidencjaSprzedazyMetadaneFormularza>, ITenantScoped;

public sealed class MetadaneFormularzaEwidencjiSprzedazyValidator : AbstractValidator<MetadaneFormularzaEwidencjiSprzedazy>
{
    public MetadaneFormularzaEwidencjiSprzedazyValidator() =>
        RuleFor(x => x.NaDzien).Must(KpirDaty.WZakresie).WithErrorCode("kpir.data").WithMessage("Data poza zakresem 2000–2200.");
}

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyEwidencjiSprzedazy : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzaFakturKasowych : IQuery<FakturyKasoweMetadaneFormularza>, ITenantScoped;

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyFakturKasowych : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneFormularzaEwidencjiSprzedazyHandler(
    KpirEwidencjeKontekst kontekst, FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneFormularzaEwidencjiSprzedazy, Result<EwidencjaSprzedazyMetadaneFormularza>>
{
    public async Task<Result<EwidencjaSprzedazyMetadaneFormularza>> Handle(MetadaneFormularzaEwidencjiSprzedazy request, CancellationToken cancellationToken)
    {
        var zaladowano = await kontekst.ZaladujAsync(request.NaDzien, cancellationToken).ConfigureAwait(false);
        if (zaladowano.IsFailure)
        {
            return zaladowano.Error;
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            KpirEwidencjeUklady.Formularz, katalog.Fields(new FormMetadataContext<DaneEwidencjiSprzedazyDto>(null, context)), cancellationToken).ConfigureAwait(false);
        var (polaPozycji, ukladPozycji) = await uklady.ZastosujFormularzAsync(
            KpirEwidencjeUklady.Pozycja, katalog.Fields(new FormMetadataContext<DanePozycjiEwidencjiSprzedazyDto>(null, context)), cancellationToken).ConfigureAwait(false);
        return new EwidencjaSprzedazyMetadaneFormularza(kontekst.NaDzien, pola, uklad, polaPozycji, ukladPozycji);
    }
}

internal sealed class MetadaneListyEwidencjiSprzedazyHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyEwidencjiSprzedazy, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyEwidencjiSprzedazy request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return await uklady.ZastosujListeAsync(
            KpirEwidencjeUklady.Lista, katalog.List<EwidencjaSprzedazyPodsumowanieDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>())), cancellationToken)
            .ConfigureAwait(false);
    }
}

internal sealed class MetadaneFormularzaFakturKasowychHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneFormularzaFakturKasowych, Result<FakturyKasoweMetadaneFormularza>>
{
    public async Task<Result<FakturyKasoweMetadaneFormularza>> Handle(MetadaneFormularzaFakturKasowych request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            KpirEwidencjeUklady.Faktura, katalog.Fields(new FormMetadataContext<DaneFakturyKasowejDto>(null, context)), cancellationToken).ConfigureAwait(false);
        var (polaU, ukladU) = await uklady.ZastosujFormularzAsync(
            KpirEwidencjeUklady.Uregulowanie, katalog.Fields(new FormMetadataContext<UregulowanieFakturyKasowejDto>(null, context)), cancellationToken).ConfigureAwait(false);
        var (polaM, ukladM) = await uklady.ZastosujFormularzAsync(
            KpirEwidencjeUklady.MetodaKasowa, katalog.Fields(new FormMetadataContext<DaneMetodyKasowejDto>(null, context)), cancellationToken).ConfigureAwait(false);
        return new FakturyKasoweMetadaneFormularza(pola, uklad, polaU, ukladU, polaM, ukladM);
    }
}

internal sealed class MetadaneListyFakturKasowychHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyFakturKasowych, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyFakturKasowych request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return await uklady.ZastosujListeAsync(
            KpirEwidencjeUklady.FakturyLista, katalog.List<FakturaKasowaDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>())), cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Akcje ewidencji wg stanu: otwarta — edycja, usunięcie, wpis do księgi; wpisana — brak (zapisy usuwa się z bufora księgi).</summary>
internal sealed class EwidencjaSprzedazyActionProvider : IActionProvider<EwidencjaSprzedazyDto>
{
    public IEnumerable<ActionDefinition> GetActions(EwidencjaSprzedazyDto e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var baza = $"/api/v1/kpir/ewidencje/{e.Id}";
        var wpisana = e.WpisyKpir.Count > 0 ? "kpir.ewidencja_wpisana" : null;
        yield return new ActionDefinition(new ResourceAction("edytuj", "kpir.ewidencja.akcja.edytuj", "PUT", baza), "kpir.ewidencje", wpisana);
        yield return new ActionDefinition(
            new ResourceAction("usun", "kpir.ewidencja.akcja.usun", "DELETE", baza, Confirm: "kpir.ewidencja.akcja.usun_potwierdz"), "kpir.ewidencje", wpisana);
        yield return new ActionDefinition(
            new ResourceAction("wpisz-do-ksiegi", "kpir.ewidencja.akcja.wpisz_do_ksiegi", "POST", $"{baza}/wpisz-do-ksiegi"), "kpir.ewidencje",
            wpisana ?? (e.Pozycje.Count == 0 ? "kpir.ewidencja_pusta" : null));
    }
}

internal sealed class EwidencjaSprzedazyActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        EwidencjeSprzedazySupport.TypZasobu, "Ewidencja sprzedaży", typeof(EwidencjaSprzedazyDto), r => ((EwidencjaSprzedazyDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "kpir.ewidencje"),
            new ActionDescriptor("usun", "Usuń", "kpir.ewidencje"),
            new ActionDescriptor("wpisz-do-ksiegi", "Wpisz do księgi", "kpir.ewidencje"),
        ]);
}

internal sealed class FakturaKasowaActionProvider : IActionProvider<FakturaKasowaDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaKasowaDto f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var baza = $"/api/v1/kpir/faktury-kasowe/{f.Id}";
        yield return new ActionDefinition(new ResourceAction("edytuj", "kpir.faktura_kasowa.akcja.edytuj", "PUT", baza), "kpir.ewidencje");
        yield return new ActionDefinition(
            new ResourceAction("usun", "kpir.faktura_kasowa.akcja.usun", "DELETE", baza, Confirm: "kpir.faktura_kasowa.akcja.usun_potwierdz"), "kpir.ewidencje");
    }
}

internal sealed class FakturaKasowaActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        FakturyKasoweSupport.TypZasobu, "Faktura kasowa", typeof(FakturaKasowaDto), r => ((FakturaKasowaDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "kpir.ewidencje"),
            new ActionDescriptor("usun", "Usuń", "kpir.ewidencje"),
        ]);
}

/// <summary>Pozycje menu ewidencji towarzyszących (grupa „Księgowość”).</summary>
internal sealed class KpirEwidencjeNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("kpir-ewidencje", "Ewidencje sprzedaży", "/kpir/ewidencje", "point_of_sale", "kpir.odczyt", 9, "Księgowość"),
        new("kpir-faktury-kasowe", "Faktury kasowe (PIT)", "/kpir/faktury-kasowe", "payments", "kpir.odczyt", 10, "Księgowość"),
    ];
}
