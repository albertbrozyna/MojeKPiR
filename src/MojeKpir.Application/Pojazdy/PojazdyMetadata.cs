using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Pojazdy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Pojazdy;

/// <summary>Zasoby układów interfejsu pojazdów (ADR-062/091): listy i formularze operacji.</summary>
public static class PojazdyUklady
{
    public const string Lista = "pojazd.lista";
    public const string Karta = "pojazd.karta";
    public const string Sposob = "pojazd.sposob";
    public const string Vat26 = "pojazd.vat26";
    public const string Wycofanie = "pojazd.wycofanie";
    public const string Leasing = "pojazd.leasing";
    public const string Zamkniecie = "pojazd.zamkniecie";
    public const string Otwarcie = "pojazd.otwarcie";
    public const string Przejazd = "pojazd.przejazd";
    public const string Przebieg = "pojazd.przebieg";
}

public sealed record Vat26Dane(DateOnly? Data);

public sealed record WycofanieDane(DateOnly Data, int? Licznik = null);

public sealed record ZamknieciePrzebieguDane(int Rok, int Miesiac, int Licznik);

public sealed record OtwarciePrzebieguDane(string? Powod);

/// <summary>Słowniki pojazdów z reguł i środki trwałe do powiązania; ładowane przed synchronicznymi dostawcami metadanych.</summary>
public sealed class PojazdKontekst(RegulyPojazdowDostep dostep, ISrodekTrwalyRepository srodki, ICurrentPermissions permissions, IBusinessCalendar kalendarz)
{
    public RegulyPojazdow? Reguly { get; private set; }

    public IReadOnlyList<FieldOption> SrodkiTrwale { get; private set; } = [];

    /// <summary>Powiązanie ze środkiem trwałym widzi i zmienia tylko osoba z dostępem do ewidencji środków trwałych.</summary>
    public bool WidziSrodki { get; private set; }

    public async Task<Result> ZaladujAsync(CancellationToken cancellationToken)
    {
        var r = await dostep.NaDzienAsync(kalendarz.Today(), cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        Reguly = r.Value;
        WidziSrodki = (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes.Contains("srodki-trwale.odczyt") == true;
        if (WidziSrodki)
        {
            SrodkiTrwale =
            [
                .. (await srodki.ListAsync(null, cancellationToken).ConfigureAwait(false)).OrderByDescending(s => s.SymbolKst is { } k && r.Value.Zasady.SymboleKst.Contains(k, StringComparer.Ordinal))
                    .Select(s => new FieldOption(s.Id.Value.ToString(), $"{s.NumerInwentarzowy} — {s.Nazwa}")),
            ];
        }

        return Result.Success();
    }
}

/// <summary>Pola karty pojazdu — nazwy zgodne z <see cref="PojazdDane"/>, słowniki i warunki z danych reguł.</summary>
internal sealed class KartaPojazduMetadataProvider(PojazdKontekst kontekst) : IFieldMetadataProvider<PojazdDane>
{
    private const string Pojazdu = "pojazd.sekcja.pojazd";
    private const string Rozliczenie = "pojazd.sekcja.rozliczenie";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PojazdDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("pojazdy.edycja");
        var r = kontekst.Reguly;
        var osobowy = new FieldCondition("rodzaj", "in", [.. (r?.Rodzaje ?? []).Where(x => x.Osobowy).Select(x => x.Kod)]);
        var majatek = new FieldCondition("tytul", "in", [.. (r?.Tytuly ?? []).Where(x => x.SrodekTrwaly).Select(x => x.Kod)]);
        return
        [
            new("numerRejestracyjny", FieldTypes.Text, "pojazd.pole.numer_rejestracyjny", 10, Pojazdu, Required: true, MaxLength: Pojazd.MaksymalnaDlugoscNumeru, Editable: e),
            new("marka", FieldTypes.Text, "pojazd.pole.marka", 20, Pojazdu, Required: true, MaxLength: Pojazd.MaksymalnaDlugoscNazwy, Editable: e),
            new("model", FieldTypes.Text, "pojazd.pole.model", 30, Pojazdu, Required: true, MaxLength: Pojazd.MaksymalnaDlugoscNazwy, Editable: e),
            new("dataOd", FieldTypes.Date, "pojazd.pole.data_od", 40, Pojazdu, Required: true, Editable: e),
            new("rodzaj", FieldTypes.Enum, "pojazd.pole.rodzaj", 50, Rozliczenie, Required: true, Editable: e, Options: [.. (r?.Rodzaje ?? []).Select(x => new FieldOption(x.Kod, $"pojazd.rodzaj.{x.Kod}"))]),
            new("tytul", FieldTypes.Enum, "pojazd.pole.tytul", 60, Rozliczenie, Required: true, Editable: e, Options: [.. (r?.Tytuly ?? []).Select(x => new FieldOption(x.Kod, $"pojazd.tytul.{x.Kod}"))]),
            new("naped", FieldTypes.Enum, "pojazd.pole.naped", 70, Rozliczenie, Required: true, Editable: e, Options: [.. (r?.Napedy ?? []).Select(x => new FieldOption(x, $"pojazd.naped.{x}"))]),
            new("emisjaCo2", FieldTypes.WholeNumber, "pojazd.pole.emisja_co2", 80, Rozliczenie, Min: 0m, Max: Pojazd.MaksymalnaEmisja, Editable: e, VisibleWhen: osobowy),
            new("wartosc", FieldTypes.Money, "pojazd.pole.wartosc", 90, Rozliczenie, Min: 0.01m, Max: Pojazd.MaksymalnaKwota, Editable: e, VisibleWhen: osobowy),
            new("wartoscUbezpieczenia", FieldTypes.Money, "pojazd.pole.wartosc_ubezpieczenia", 100, Rozliczenie, Min: 0.01m, Max: Pojazd.MaksymalnaKwota, Editable: e, VisibleWhen: osobowy),
            new("srodekTrwalyId", FieldTypes.Enum, "pojazd.pole.srodek_trwaly", 110, Rozliczenie, Options: kontekst.SrodkiTrwale, Editable: e, Visible: kontekst.WidziSrodki, VisibleWhen: majatek),
            new("dataNabycia", FieldTypes.Date, "pojazd.pole.data_nabycia", 112, Rozliczenie, Editable: e, VisibleWhen: majatek),
            new("vatNabycia", FieldTypes.Money, "pojazd.pole.vat_nabycia", 114, Rozliczenie, Min: 0.01m, Max: Pojazd.MaksymalnaKwota, Editable: e, VisibleWhen: majatek),
            new("uwagi", FieldTypes.Textarea, "pojazd.pole.uwagi", 120, Pojazdu, MaxLength: Pojazd.MaksymalnaDlugoscUwag, Editable: e),
        ];
    }
}

internal sealed class SposobUzytkowaniaMetadataProvider(PojazdKontekst kontekst) : IFieldMetadataProvider<ZmianaSposobuDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ZmianaSposobuDane> context)
    {
        var podstawy = kontekst.Reguly?.Podstawy ?? [];
        var wylaczny = new FieldCondition("sposob", "eq", [nameof(SposobUzytkowania.Wylaczny)]);
        return
        [
            new("od", FieldTypes.Date, "pojazd.pole.od", 10, Required: true),
            new("sposob", FieldTypes.Enum, "pojazd.pole.sposob", 20, Required: true,
                Options: [.. Enum.GetValues<SposobUzytkowania>().Select(s => new FieldOption(s.ToString(), PojazdySupport.KluczSposobu(s)))]),
            new("podstawa", FieldTypes.Enum, "pojazd.pole.podstawa", 30, VisibleWhen: wylaczny, RequiredWhen: wylaczny,
                Options: [.. podstawy.Select(p => new FieldOption(p.Kod, $"pojazd.podstawa.{p.Kod}"))]),
            new("licznik", FieldTypes.WholeNumber, "pojazd.pole.licznik_dnia", 40, Min: 0m, Max: Pojazd.MaksymalnyLicznik,
                RequiredWhen: new FieldCondition("podstawa", "in", [.. podstawy.Where(p => p.WymagaEwidencji).Select(p => p.Kod)])),
            new("pierwszyWydatek", FieldTypes.Date, "pojazd.pole.pierwszy_wydatek", 50,
                VisibleWhen: new FieldCondition("podstawa", "in", [.. podstawy.Where(p => p.WymagaVat26).Select(p => p.Kod)])),
        ];
    }
}

internal sealed class Vat26MetadataProvider : IFieldMetadataProvider<Vat26Dane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<Vat26Dane> context) => [new("data", FieldTypes.Date, "pojazd.pole.vat26", 10)];
}

internal sealed class WycofanieMetadataProvider : IFieldMetadataProvider<WycofanieDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<WycofanieDane> context) =>
    [
        new("data", FieldTypes.Date, "pojazd.pole.data_do", 10, Required: true),
        new("licznik", FieldTypes.WholeNumber, "pojazd.pole.licznik_wycofania", 20, Min: 0m, Max: Pojazd.MaksymalnyLicznik),
    ];
}

internal sealed class ZamknieciePrzebieguMetadataProvider : IFieldMetadataProvider<ZamknieciePrzebieguDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ZamknieciePrzebieguDane> context) =>
    [
        new("rok", FieldTypes.WholeNumber, "pojazd.pole.rok", 10, Required: true, Min: 2000m, Max: 2200m),
        new("miesiac", FieldTypes.WholeNumber, "pojazd.pole.miesiac", 20, Required: true, Min: 1m, Max: 12m),
        new("licznik", FieldTypes.WholeNumber, "pojazd.pole.licznik_konca", 30, Required: true, Min: 0m, Max: Pojazd.MaksymalnyLicznik),
    ];
}

internal sealed class OtwarciePrzebieguMetadataProvider : IFieldMetadataProvider<OtwarciePrzebieguDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<OtwarciePrzebieguDane> context) =>
        [new("powod", FieldTypes.Textarea, "pojazd.pole.powod", 10, Required: true, MaxLength: Pojazd.MaksymalnaDlugoscPowodu)];
}

internal sealed class PrzejazdMetadataProvider : IFieldMetadataProvider<PrzejazdDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PrzejazdDane> context)
    {
        var udostepnienie = new FieldCondition("udostepnienie", "eq", ["true"]);
        var wyjazd = new FieldCondition("udostepnienie", "ne", ["true"]);
        return
        [
            new("data", FieldTypes.Date, "przejazd.pole.data", 10, Required: true),
            new("cel", FieldTypes.Text, "przejazd.pole.cel", 20, Required: true, MaxLength: Przejazd.MaksymalnaDlugoscCelu),
            new("trasa", FieldTypes.Text, "przejazd.pole.trasa", 30, MaxLength: Przejazd.MaksymalnaDlugoscTrasy, RequiredWhen: wyjazd),
            new("km", FieldTypes.WholeNumber, "przejazd.pole.km", 40, Min: 1m, Max: Przejazd.MaksymalnaLiczbaKm, VisibleWhen: wyjazd, RequiredWhen: wyjazd),
            new("kierowca", FieldTypes.Text, "przejazd.pole.kierowca", 50, Required: true, MaxLength: Przejazd.MaksymalnaDlugoscKierowcy),
            new("udostepnienie", FieldTypes.Boolean, "przejazd.pole.udostepnienie", 60, HasDefault: true),
            new("licznikWydania", FieldTypes.WholeNumber, "przejazd.pole.licznik_wydania", 70, Min: 0m, Max: Pojazd.MaksymalnyLicznik, VisibleWhen: udostepnienie, RequiredWhen: udostepnienie),
            new("licznikZwrotu", FieldTypes.WholeNumber, "przejazd.pole.licznik_zwrotu", 80, Min: 0m, Max: Pojazd.MaksymalnyLicznik, VisibleWhen: udostepnienie, RequiredWhen: udostepnienie),
        ];
    }
}

internal sealed class PojazdyListMetadataProvider(PojazdKontekst kontekst) : IListMetadataProvider<PojazdPodsumowanieDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("numerRejestracyjny", "pojazd.pole.numer_rejestracyjny", FieldTypes.Text, 10),
            new("marka", "pojazd.pole.marka", FieldTypes.Text, 20),
            new("model", "pojazd.pole.model", FieldTypes.Text, 30),
            new("rodzaj", "pojazd.pole.rodzaj", FieldTypes.Enum, 40, Options: [.. (kontekst.Reguly?.Rodzaje ?? []).Select(x => new FieldOption(x.Kod, $"pojazd.rodzaj.{x.Kod}"))]),
            new("tytul", "pojazd.pole.tytul", FieldTypes.Enum, 50, Options: [.. (kontekst.Reguly?.Tytuly ?? []).Select(x => new FieldOption(x.Kod, $"pojazd.tytul.{x.Kod}"))]),
            new("sposob", "pojazd.pole.sposob", FieldTypes.Enum, 60, Options: [.. Enum.GetValues<SposobUzytkowania>().Select(s => new FieldOption(s.ToString(), PojazdySupport.KluczSposobu(s)))]),
            new("procentVat", "pojazd.kolumna.procent_vat", FieldTypes.DecimalNumber, 70),
            new("procentKup", "pojazd.kolumna.procent_kup", FieldTypes.DecimalNumber, 80),
            new("dataOd", "pojazd.pole.data_od", FieldTypes.Date, 90),
            new("dataDo", "pojazd.pole.data_do", FieldTypes.Date, 100),
        ],
        [],
        []);
}

/// <summary>Kolumny ewidencji przebiegu (<c>GET /pojazdy/{id}/przebieg</c>).</summary>
internal sealed class PrzebiegListMetadataProvider : IListMetadataProvider<PrzejazdDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("numer", "przejazd.pole.numer", FieldTypes.WholeNumber, 10),
            new("data", "przejazd.pole.data", FieldTypes.Date, 20),
            new("cel", "przejazd.pole.cel", FieldTypes.Text, 30),
            new("trasa", "przejazd.pole.trasa", FieldTypes.Text, 40),
            new("km", "przejazd.pole.km", FieldTypes.WholeNumber, 50),
            new("kierowca", "przejazd.pole.kierowca", FieldTypes.Text, 60),
            new("licznikWydania", "przejazd.pole.licznik_wydania", FieldTypes.WholeNumber, 70),
            new("licznikZwrotu", "przejazd.pole.licznik_zwrotu", FieldTypes.WholeNumber, 80),
        ],
        [],
        []);
}

// ---------- Układy ----------

internal sealed class KartaPojazduUklad(FormMetadataCatalog katalog, PojazdKontekst kontekst, ICustomFieldsService poleWlasne) : FormularzUkladZasob<PojazdDane>(katalog)
{
    public override string Klucz => PojazdyUklady.Karta;

    public override string Nazwa => "Pojazd — karta";

    public override string WymaganeUprawnienie => "pojazdy.odczyt";

    protected override async Task PrzygotujAsync(CancellationToken cancellationToken)
    {
        await kontekst.ZaladujAsync(cancellationToken).ConfigureAwait(false);
        await poleWlasne.PreloadAsync(PojazdySupport.TypZasobu, cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class SposobUzytkowaniaUklad(FormMetadataCatalog katalog, PojazdKontekst kontekst) : FormularzUkladZasob<ZmianaSposobuDane>(katalog)
{
    public override string Klucz => PojazdyUklady.Sposob;

    public override string Nazwa => "Pojazd — sposób używania";

    public override string WymaganeUprawnienie => "pojazdy.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => kontekst.ZaladujAsync(cancellationToken);
}

internal sealed class Vat26Uklad(FormMetadataCatalog katalog) : FormularzUkladZasob<Vat26Dane>(katalog)
{
    public override string Klucz => PojazdyUklady.Vat26;

    public override string Nazwa => "Pojazd — informacja VAT-26";

    public override string WymaganeUprawnienie => "pojazdy.odczyt";
}

internal sealed class WycofanieUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<WycofanieDane>(katalog)
{
    public override string Klucz => PojazdyUklady.Wycofanie;

    public override string Nazwa => "Pojazd — wycofanie z działalności";

    public override string WymaganeUprawnienie => "pojazdy.odczyt";
}

internal sealed class ZamknieciePrzebieguUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<ZamknieciePrzebieguDane>(katalog)
{
    public override string Klucz => PojazdyUklady.Zamkniecie;

    public override string Nazwa => "Ewidencja przebiegu — zamknięcie miesiąca";

    public override string WymaganeUprawnienie => "pojazdy.odczyt";
}

internal sealed class OtwarciePrzebieguUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<OtwarciePrzebieguDane>(katalog)
{
    public override string Klucz => PojazdyUklady.Otwarcie;

    public override string Nazwa => "Ewidencja przebiegu — otwarcie miesiąca";

    public override string WymaganeUprawnienie => "pojazdy.odczyt";
}

internal sealed class PrzejazdUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<PrzejazdDane>(katalog)
{
    public override string Klucz => PojazdyUklady.Przejazd;

    public override string Nazwa => "Ewidencja przebiegu — wpis";

    public override string WymaganeUprawnienie => "pojazdy.odczyt";
}

internal sealed class PojazdyListaUklad(FormMetadataCatalog katalog, PojazdKontekst kontekst, ICustomFieldsService poleWlasne) : ListaUkladZasob<PojazdPodsumowanieDto>(katalog)
{
    public override string Klucz => PojazdyUklady.Lista;

    public override string Nazwa => "Pojazdy — lista";

    public override string WymaganeUprawnienie => "pojazdy.odczyt";

    protected override async Task PrzygotujAsync(CancellationToken cancellationToken)
    {
        await kontekst.ZaladujAsync(cancellationToken).ConfigureAwait(false);
        await poleWlasne.PreloadAsync(PojazdySupport.TypZasobu, cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class PrzebiegListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<PrzejazdDto>(katalog)
{
    public override string Klucz => PojazdyUklady.Przebieg;

    public override string Nazwa => "Ewidencja przebiegu — wpisy";

    public override string WymaganeUprawnienie => "pojazdy.odczyt";
}

// ---------- Zapytania o metadane ----------

public sealed record FormularzPojazdu(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

public sealed record PojazdyMetadaneFormularzy(
    FormularzPojazdu Karta, FormularzPojazdu Sposob, FormularzPojazdu Vat26, FormularzPojazdu Wycofanie, FormularzPojazdu Zamkniecie, FormularzPojazdu Otwarcie, FormularzPojazdu Przejazd,
    FormularzPojazdu Leasing);

[RequiresPermission("pojazdy.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzyPojazdu : IQuery<PojazdyMetadaneFormularzy>, ITenantScoped;

[RequiresPermission("pojazdy.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyPojazdow : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("pojazdy.odczyt")]
[AllowApiKey]
public sealed record MetadanePrzebiegu : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadanePojazdowHandler(
    PojazdKontekst kontekst, FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady, ICustomFieldsService poleWlasne)
    : IRequestHandler<MetadaneFormularzyPojazdu, Result<PojazdyMetadaneFormularzy>>, IRequestHandler<MetadaneListyPojazdow, Result<ListMetadata>>, IRequestHandler<MetadanePrzebiegu, Result<ListMetadata>>
{
    public async Task<Result<PojazdyMetadaneFormularzy>> Handle(MetadaneFormularzyPojazdu request, CancellationToken cancellationToken)
    {
        var c = await PrzygotujAsync(cancellationToken).ConfigureAwait(false);
        if (c.IsFailure)
        {
            return c.Error;
        }

        async Task<FormularzPojazdu> Formularz<T>(string klucz)
            where T : class
        {
            var (pola, uklad) = await uklady.ZastosujFormularzAsync(klucz, katalog.Fields(new FormMetadataContext<T>(null, c.Value)), cancellationToken).ConfigureAwait(false);
            return new FormularzPojazdu(pola, uklad);
        }

        return new PojazdyMetadaneFormularzy(
            await Formularz<PojazdDane>(PojazdyUklady.Karta).ConfigureAwait(false),
            await Formularz<ZmianaSposobuDane>(PojazdyUklady.Sposob).ConfigureAwait(false),
            await Formularz<Vat26Dane>(PojazdyUklady.Vat26).ConfigureAwait(false),
            await Formularz<WycofanieDane>(PojazdyUklady.Wycofanie).ConfigureAwait(false),
            await Formularz<ZamknieciePrzebieguDane>(PojazdyUklady.Zamkniecie).ConfigureAwait(false),
            await Formularz<OtwarciePrzebieguDane>(PojazdyUklady.Otwarcie).ConfigureAwait(false),
            await Formularz<PrzejazdDane>(PojazdyUklady.Przejazd).ConfigureAwait(false),
            await Formularz<UmowaLeasinguDane>(PojazdyUklady.Leasing).ConfigureAwait(false));
    }

    public Task<Result<ListMetadata>> Handle(MetadaneListyPojazdow request, CancellationToken cancellationToken) => ListaAsync<PojazdPodsumowanieDto>(PojazdyUklady.Lista, cancellationToken);

    public Task<Result<ListMetadata>> Handle(MetadanePrzebiegu request, CancellationToken cancellationToken) => ListaAsync<PrzejazdDto>(PojazdyUklady.Przebieg, cancellationToken);

    private async Task<Result<ListMetadata>> ListaAsync<T>(string klucz, CancellationToken ct)
        where T : class
    {
        var c = await PrzygotujAsync(ct).ConfigureAwait(false);
        return c.IsFailure ? c.Error : await uklady.ZastosujListeAsync(klucz, katalog.List<T>(c.Value), ct).ConfigureAwait(false);
    }

    private async Task<Result<ActionContext>> PrzygotujAsync(CancellationToken ct)
    {
        var zaladowano = await kontekst.ZaladujAsync(ct).ConfigureAwait(false);
        if (zaladowano.IsFailure)
        {
            return zaladowano.Error;
        }

        await poleWlasne.PreloadAsync(PojazdySupport.TypZasobu, ct).ConfigureAwait(false);
        return new ActionContext((await permissions.GetAsync(ct).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
    }
}

// ---------- Akcje ----------

/// <summary>Akcje karty wg stanu: używany — zmiany, ewidencja i wycofanie; wycofany — przywrócenie.</summary>
internal sealed class PojazdActionProvider : IActionProvider<PojazdDto>
{
    public IEnumerable<ActionDefinition> GetActions(PojazdDto p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var baza = $"/api/v1/pojazdy/{p.Id}";
        var wycofany = p.DataDo is null ? null : "pojazd.wycofany";
        var bezEwidencji = p.Ewidencja ? null : "pojazd.bez_ewidencji";
        yield return new ActionDefinition(new ResourceAction("edytuj", "pojazd.akcja.edytuj", "PUT", baza), "pojazdy.edycja");
        yield return new ActionDefinition(new ResourceAction("sposob", "pojazd.akcja.sposob", "POST", $"{baza}/sposob"), "pojazdy.edycja", wycofany);
        yield return new ActionDefinition(new ResourceAction("vat-26", "pojazd.akcja.vat26", "PUT", $"{baza}/vat-26"), "pojazdy.edycja", p.Vat26Dotyczy ? null : wycofany ?? "pojazd.vat26_nie_dotyczy");
        yield return new ActionDefinition(new ResourceAction("leasing", "pojazd.akcja.leasing", "PUT", $"{baza}/leasing"), "pojazdy.edycja", p.LeasingDotyczy ? null : Pojazd.KodBezLeasingu);
        if (p.Leasing)
        {
            yield return new ActionDefinition(new ResourceAction("usun-leasing", "pojazd.akcja.usun_leasing", "DELETE", $"{baza}/leasing", Confirm: "pojazd.akcja.usun_leasing_potwierdz"), "pojazdy.edycja");
        }

        yield return new ActionDefinition(new ResourceAction("wpis", "pojazd.akcja.wpis", "POST", $"{baza}/przebieg"), "pojazdy.przebieg", bezEwidencji);
        yield return new ActionDefinition(new ResourceAction("zamknij", "pojazd.akcja.zamknij", "POST", $"{baza}/przebieg/zamknij"), "pojazdy.przebieg", bezEwidencji);
        yield return new ActionDefinition(new ResourceAction("otworz", "pojazd.akcja.otworz", "POST", $"{baza}/przebieg/otworz"), "pojazdy.przebieg", p.MoznaOtworzyc ? null : "pojazd.brak_zamknietych");
        yield return new ActionDefinition(new ResourceAction("wycofaj", "pojazd.akcja.wycofaj", "POST", $"{baza}/wycofaj"), "pojazdy.edycja", wycofany);
        yield return new ActionDefinition(new ResourceAction("przywroc", "pojazd.akcja.przywroc", "POST", $"{baza}/przywroc", Confirm: "pojazd.akcja.przywroc_potwierdz"), "pojazdy.edycja", wycofany is null ? "pojazd.uzywany" : null);
        yield return new ActionDefinition(new ResourceAction("usun", "pojazd.akcja.usun", "DELETE", baza, Confirm: "pojazd.akcja.usun_potwierdz"), "pojazdy.edycja", p.Zamkniecia.Count > 0 ? "pojazd.uzyty" : null);
    }
}

internal sealed class PojazdActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        PojazdySupport.TypZasobu, "Pojazd", typeof(PojazdDto), r => ((PojazdDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "pojazdy.edycja"),
            new ActionDescriptor("sposob", "Zmień sposób używania", "pojazdy.edycja"),
            new ActionDescriptor("vat-26", "Informacja VAT-26", "pojazdy.edycja"),
            new ActionDescriptor("leasing", "Umowa leasingu", "pojazdy.edycja"),
            new ActionDescriptor("usun-leasing", "Usuń umowę leasingu", "pojazdy.edycja"),
            new ActionDescriptor("wpis", "Dodaj przejazd", "pojazdy.przebieg"),
            new ActionDescriptor("zamknij", "Zamknij miesiąc ewidencji", "pojazdy.przebieg"),
            new ActionDescriptor("otworz", "Otwórz ostatni miesiąc", "pojazdy.przebieg"),
            new ActionDescriptor("wycofaj", "Wycofaj z działalności", "pojazdy.edycja"),
            new ActionDescriptor("przywroc", "Przywróć", "pojazdy.edycja"),
            new ActionDescriptor("usun", "Usuń", "pojazdy.edycja"),
        ]);
}

// ---------- Pola własne ----------

internal sealed class PojazdCustomFieldsHost : ICustomFieldsHost
{
    public string EntityType => PojazdySupport.TypZasobu;

    public string DisplayName => "Pojazd";

    public Type EntityClrType => typeof(Pojazd);

    public string WritePermission => "pojazdy.edycja";
}

/// <summary>Pojazd jako cel referencji z innych pól własnych.</summary>
internal sealed class PojazdReferenceTarget(IPojazdRepository pojazdy) : ICustomFieldReferenceTarget
{
    public string EntityType => PojazdySupport.TypZasobu;

    public async Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) => await pojazdy.GetAsync(new PojazdId(id), cancellationToken).ConfigureAwait(false) is not null;
}

internal sealed class PojazdCustomFieldsFormMetadata(ICustomFieldsService service, CustomFieldRegistry registry) : IFieldMetadataProvider<PojazdDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PojazdDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return CustomFieldsMetadata.Fields(registry.Host(PojazdySupport.TypZasobu)!, service, registry, context.Permissions, true);
    }
}

internal sealed class PojazdCustomFieldsListMetadata(ICustomFieldsService service, CustomFieldRegistry registry) : IListMetadataProvider<PojazdPodsumowanieDto>
{
    public ListMetadata Get(ActionContext permissions) => CustomFieldsMetadata.List(registry.Host(PojazdySupport.TypZasobu)!, service, registry);
}
