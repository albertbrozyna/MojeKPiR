using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Cykliczne;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Cykliczne;

/// <summary>Zasoby układów interfejsu faktur cyklicznych (ADR-062).</summary>
public static class CykliczneUklady
{
    public const string Lista = "faktury_cykliczne.lista";
    public const string Formularz = "faktury_cykliczne.formularz";
    public const string Pozycja = "faktury_cykliczne.pozycja";
}

internal sealed class HarmonogramListMetadataProvider : IListMetadataProvider<HarmonogramDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("nazwa", "cykliczne.pole.nazwa", FieldTypes.Text, 10, Sortable: true, SortKey: "nazwa"),
            new("kontrahentNazwa", "cykliczne.pole.kontrahent", FieldTypes.Text, 20),
            new("czestotliwosc", "cykliczne.pole.czestotliwosc", FieldTypes.Enum, 30, Options: RozrachunkiPola.Opcje<CzestotliwoscFaktur>("cykliczne.czestotliwosc")),
            new("nastepnaData", "cykliczne.pole.nastepna_data", FieldTypes.Date, 40, Sortable: true, SortKey: "nastepnaData"),
            new("tryb", "cykliczne.pole.tryb", FieldTypes.Enum, 50, Options: RozrachunkiPola.Opcje<TrybHarmonogramu>("cykliczne.tryb")),
            new("wystawiono", "cykliczne.pole.wystawiono", FieldTypes.WholeNumber, 60),
            new("status", "cykliczne.pole.status", FieldTypes.Enum, 70, Options: RozrachunkiPola.Opcje<StatusHarmonogramu>("cykliczne.status")),
        ],
        [
            new("q", "cykliczne.filtr.q", FieldTypes.Text),
            new("status", "cykliczne.pole.status", FieldTypes.Enum, RozrachunkiPola.Opcje<StatusHarmonogramu>("cykliczne.status")),
        ],
        ["nazwa", "nastepnaData", "utworzonoO"]);
}

internal sealed class HarmonogramFormularz(FakturaSlownikiKontekst slowniki, TranslationCatalog jezyki) : IFieldMetadataProvider<HarmonogramDane>
{
    private const string Umowa = "cykliczne.sekcja.umowa";
    private const string Rytm = "cykliczne.sekcja.rytm";
    private const string Tresc = "cykliczne.sekcja.faktura";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<HarmonogramDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has(CykliczneSupport.Edycja);
        var tydzien = new FieldCondition("czestotliwosc", "eq", [nameof(CzestotliwoscFaktur.Tydzien)]);
        var miesiac = new FieldCondition("czestotliwosc", "in", [nameof(CzestotliwoscFaktur.Miesiac), nameof(CzestotliwoscFaktur.Kwartal), nameof(CzestotliwoscFaktur.Rok)]);
        return
        [
            new("nazwa", FieldTypes.Text, "cykliczne.pole.nazwa", 10, Umowa, Required: true, MaxLength: HarmonogramFaktur.MaksymalnaDlugoscNazwy, Editable: e),
            new("kontrahentId", FieldTypes.Lookup, "cykliczne.pole.kontrahent", 20, Umowa, Required: true, LookupSource: ZakupFieldMetadataProvider.LookupKontrahent, Editable: e),
            new("czestotliwosc", FieldTypes.Enum, "cykliczne.pole.czestotliwosc", 30, Rytm, Required: true, Options: RozrachunkiPola.Opcje<CzestotliwoscFaktur>("cykliczne.czestotliwosc"), Editable: e, HasDefault: true),
            new("co", FieldTypes.WholeNumber, "cykliczne.pole.co", 40, Rytm, Min: 1m, Max: RytmHarmonogramu.MaksCo, Editable: e, HasDefault: true),
            new("dataPoczatku", FieldTypes.Date, "cykliczne.pole.data_poczatku", 50, Rytm, Required: true, Editable: e, HasDefault: true),
            new("dzienMiesiaca", FieldTypes.WholeNumber, "cykliczne.pole.dzien_miesiaca", 60, Rytm, Min: 1m, Max: 31m, Editable: e, VisibleWhen: miesiac),
            new("dzienTygodnia", FieldTypes.WholeNumber, "cykliczne.pole.dzien_tygodnia", 65, Rytm, Min: 1m, Max: 7m, Editable: e, VisibleWhen: tydzien),
            new("przesuniecie", FieldTypes.Enum, "cykliczne.pole.przesuniecie", 70, Rytm, Options: RozrachunkiPola.Opcje<PrzesuniecieNaDzienRoboczy>("cykliczne.przesuniecie"), Editable: e, HasDefault: true),
            new("dataKonca", FieldTypes.Date, "cykliczne.pole.data_konca", 80, Rytm, Editable: e),
            new("liczbaWystawien", FieldTypes.WholeNumber, "cykliczne.pole.liczba_wystawien", 90, Rytm, Min: 1m, Max: HarmonogramFaktur.MaksLiczbaWystawien, Editable: e),
            new("okres", FieldTypes.Enum, "cykliczne.pole.okres", 100, Rytm, Options: RozrachunkiPola.Opcje<OkresFaktury>("cykliczne.okres"), Editable: e, HasDefault: true),
            new("dataSprzedazy", FieldTypes.Enum, "cykliczne.pole.data_sprzedazy", 110, Tresc, Options: RozrachunkiPola.Opcje<DataSprzedazyCyklu>("cykliczne.data_sprzedazy"), Editable: e, HasDefault: true),
            new("dniPlatnosci", FieldTypes.WholeNumber, "cykliczne.pole.dni_platnosci", 120, Tresc, Min: 0m, Max: TrescFakturyCyklicznej.MaksDniPlatnosci, Editable: e),
            new("waluta", FieldTypes.Text, "faktura.pole.waluta", 130, Tresc, MaxLength: 3, Pattern: "^[A-Z]{3}$", Editable: e, HasDefault: true),
            new("jezyk", FieldTypes.Enum, "cykliczne.pole.jezyk", 140, Tresc, Options: Dokumenty.Wydruki.WydrukiMetadane.Jezyki(jezyki), Editable: e, HasDefault: true),
            new("metodaLiczenia", FieldTypes.Enum, "faktura.pole.metoda_liczenia", 150, Tresc, Options: RozrachunkiPola.Opcje<MetodaLiczeniaFaktury>("faktura.metoda_liczenia"), Editable: e, HasDefault: true),
            new("mechanizmPodzielonejPlatnosci", FieldTypes.Boolean, "faktura.pole.mpp", 160, Tresc, Editable: e, HasDefault: true),
            slowniki.Podstawy is { } podstawy
                ? new("podstawaZwolnieniaKod", FieldTypes.Enum, "faktura.pole.podstawa_zwolnienia", 170, Tresc, Options: podstawy, Editable: e)
                : new("podstawaZwolnieniaKod", FieldTypes.Text, "faktura.pole.podstawa_zwolnienia", 170, Tresc, MaxLength: 32, Editable: e),
            new("podstawaZwolnieniaPrzepis", FieldTypes.Text, "faktura.pole.podstawa_zwolnienia_przepis", 180, Tresc, MaxLength: Faktura.MaksymalnaDlugoscPodstawy, Editable: e,
                VisibleWhen: new FieldCondition("podstawaZwolnieniaKod", "notEmpty")),
            new("uwagi", FieldTypes.Textarea, "faktura.pole.uwagi", 190, Tresc, MaxLength: Faktura.MaksymalnaDlugoscUwag, Editable: e),
        ];
    }
}

/// <summary>Pozycja wzorca; zmiany ceny edytuje się listą obok pozycji.</summary>
internal sealed class PozycjaHarmonogramuFormularz(FakturaSlownikiKontekst slowniki) : IFieldMetadataProvider<PozycjaHarmonogramuDane>
{
    private const string Sekcja = "faktura.sekcja.pozycja";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PozycjaHarmonogramuDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has(CykliczneSupport.Edycja);
        var stala = new FieldCondition("zrodloCeny", "ne", [nameof(ZrodloCeny.Katalog)]);
        return
        [
            new("nazwa", FieldTypes.Text, "faktura.pozycja.nazwa", 10, Sekcja, Required: true, MaxLength: Faktura.MaksymalnaDlugoscPozycji, Editable: e),
            new("ilosc", FieldTypes.DecimalNumber, "faktura.pozycja.ilosc", 20, Sekcja, Required: true, Min: 0.0001m, Max: Faktura.MaksymalnaKwota, Editable: e),
            new("jednostka", FieldTypes.Text, "faktura.pozycja.jednostka", 30, Sekcja, MaxLength: Faktura.MaksymalnaDlugoscJednostki, Editable: e),
            new("zrodloCeny", FieldTypes.Enum, "cykliczne.pole.zrodlo_ceny", 35, Sekcja, Options: RozrachunkiPola.Opcje<ZrodloCeny>("cykliczne.zrodlo_ceny"), Editable: e, HasDefault: true),
            new("cenaJednostkowa", FieldTypes.DecimalNumber, "faktura.pozycja.cena", 40, Sekcja, Min: 0m, Max: Faktura.MaksymalnaKwota, Editable: e, VisibleWhen: stala, RequiredWhen: stala),
            slowniki.Stawki is { } stawki
                ? new("stawkaVat", FieldTypes.Enum, "faktura.pozycja.stawka", 50, Sekcja, Required: true, Options: stawki, Editable: e)
                : new("stawkaVat", FieldTypes.Text, "faktura.pozycja.stawka", 50, Sekcja, Required: true, MaxLength: Faktura.MaksymalnaDlugoscStawki, Editable: e),
            .. slowniki.StawkiRyczaltu is { } ryczalt
                ? (IEnumerable<FieldMetadata>)[new("stawkaRyczaltu", FieldTypes.Enum, "faktura.pozycja.stawka_ryczaltu", 55, Sekcja, Options: ryczalt, Editable: e)]
                : [],
            new("pkwiu", FieldTypes.Text, "faktura.pozycja.pkwiu", 60, Sekcja, MaxLength: 16, Pattern: "^[0-9.]{2,16}$", Editable: e),
            new("cn", FieldTypes.Text, "faktura.pozycja.cn", 65, Sekcja, MaxLength: Faktura.MaksymalnaDlugoscCn, Pattern: "^[0-9]{4,10}$", Editable: e),
        ];
    }
}

internal sealed class HarmonogramyUklad(FormMetadataCatalog katalog) : ListaUkladZasob<HarmonogramDto>(katalog)
{
    public override string Klucz => CykliczneUklady.Lista;

    public override string Nazwa => "Faktury cykliczne — lista";

    public override string WymaganeUprawnienie => CykliczneSupport.Odczyt;
}

internal sealed class HarmonogramUklad(FormMetadataCatalog katalog, FakturaSlownikiKontekst slowniki) : FormularzUkladZasob<HarmonogramDane>(katalog)
{
    public override string Klucz => CykliczneUklady.Formularz;

    public override string Nazwa => "Faktura cykliczna — formularz";

    public override string WymaganeUprawnienie => CykliczneSupport.Odczyt;

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => slowniki.ZaladujAsync(null, cancellationToken);
}

internal sealed class PozycjaHarmonogramuUklad(FormMetadataCatalog katalog, FakturaSlownikiKontekst slowniki) : FormularzUkladZasob<PozycjaHarmonogramuDane>(katalog)
{
    public override string Klucz => CykliczneUklady.Pozycja;

    public override string Nazwa => "Faktura cykliczna — pozycja";

    public override string WymaganeUprawnienie => CykliczneSupport.Odczyt;

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => slowniki.ZaladujAsync(null, cancellationToken);
}

/// <summary><see cref="Katalog"/> — użytkownik może wybierać pozycje z katalogu.</summary>
public sealed record CykliczneMetadaneFormularza(
    IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad, IReadOnlyList<FieldMetadata> PolaPozycji, UkladZastosowanyDto? UkladPozycji, bool Katalog);

[RequiresPermission(CykliczneSupport.Odczyt)]
[AllowApiKey]
public sealed record MetadaneListyHarmonogramow : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission(CykliczneSupport.Odczyt)]
[AllowApiKey]
public sealed record MetadaneHarmonogramu : IQuery<CykliczneMetadaneFormularza>, ITenantScoped;

internal sealed class CykliczneMetadaneHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady, FakturaSlownikiKontekst slowniki)
    : IRequestHandler<MetadaneListyHarmonogramow, Result<ListMetadata>>, IRequestHandler<MetadaneHarmonogramu, Result<CykliczneMetadaneFormularza>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyHarmonogramow request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            CykliczneUklady.Lista, catalog.List<HarmonogramDto>(await RozrachunkiPola.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);

    public async Task<Result<CykliczneMetadaneFormularza>> Handle(MetadaneHarmonogramu request, CancellationToken cancellationToken)
    {
        await slowniki.ZaladujAsync(null, cancellationToken).ConfigureAwait(false);
        var context = await RozrachunkiPola.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false);
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            CykliczneUklady.Formularz, catalog.Fields(new FormMetadataContext<HarmonogramDane>(null, context)), cancellationToken).ConfigureAwait(false);
        var (polaPozycji, ukladPozycji) = await uklady.ZastosujFormularzAsync(
            CykliczneUklady.Pozycja, catalog.Fields(new FormMetadataContext<PozycjaHarmonogramuDane>(null, context)), cancellationToken).ConfigureAwait(false);
        return new CykliczneMetadaneFormularza(pola, uklad, polaPozycji, ukladPozycji, context.Has("katalog.odczyt") && context.Has(CykliczneSupport.Edycja));
    }
}

internal sealed class HarmonogramActionProvider : IActionProvider<HarmonogramDto>
{
    public IEnumerable<ActionDefinition> GetActions(HarmonogramDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var url = $"/api/v1/faktury-cykliczne/{resource.Id}";
        var roboczy = resource.Status == nameof(StatusHarmonogramu.Roboczy) ? null : "cykliczne.nie_roboczy";
        var aktywny = resource.Status == nameof(StatusHarmonogramu.Aktywny) ? null : "cykliczne.nie_aktywny";
        var zakonczony = resource.Status == nameof(StatusHarmonogramu.Zakonczony) ? "cykliczne.zakonczony" : null;
        var szkice = resource.Tryb == nameof(TrybHarmonogramu.Szkic);
        yield return new ActionDefinition(new ResourceAction("uruchom", "cykliczne.akcja.uruchom", "POST", $"{url}/uruchom"), CykliczneSupport.Edycja, roboczy);
        yield return new ActionDefinition(
            new ResourceAction("wznow", "cykliczne.akcja.wznow", "POST", $"{url}/wznow"), CykliczneSupport.Edycja,
            zakonczony ?? (resource.Status == nameof(StatusHarmonogramu.Wstrzymany) ? null : "cykliczne.nie_wstrzymany"));
        yield return new ActionDefinition(new ResourceAction("przygotuj", "cykliczne.akcja.przygotuj", "POST", $"{url}/przygotuj"), CykliczneSupport.Edycja, aktywny);
        yield return new ActionDefinition(new ResourceAction("wstrzymaj", "cykliczne.akcja.wstrzymaj", "POST", $"{url}/wstrzymaj"), CykliczneSupport.Edycja, aktywny);
        yield return new ActionDefinition(new ResourceAction("edytuj", "cykliczne.akcja.edytuj", "PUT", url), CykliczneSupport.Edycja);

        // Adres jest wzorcem: pomija się jeden wskazany termin.
        yield return new ActionDefinition(new ResourceAction("pomin", "cykliczne.akcja.pomin", "POST", $"{url}/terminy/{{termin}}/pomin"), CykliczneSupport.Edycja, zakonczony);
        yield return new ActionDefinition(
            new ResourceAction("wlacz_automat", resource.WymagaPotwierdzenia ? "cykliczne.akcja.potwierdz_automat" : "cykliczne.akcja.wlacz_automat", "POST", $"{url}/automat"),
            CykliczneSupport.Automat, zakonczony);
        yield return new ActionDefinition(
            new ResourceAction("wylacz_automat", "cykliczne.akcja.wylacz_automat", "DELETE", $"{url}/automat"), CykliczneSupport.Edycja, szkice ? "cykliczne.automat_wylaczony" : null);
        yield return new ActionDefinition(new ResourceAction("usun", "cykliczne.akcja.usun", "DELETE", url), CykliczneSupport.Edycja, roboczy);
    }
}

internal sealed class HarmonogramActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        CykliczneSupport.TypZasobu, "Faktura cykliczna", typeof(HarmonogramDto), r => ((HarmonogramDto)r).Id.ToString(),
        [
            new ActionDescriptor("uruchom", "Uruchom", CykliczneSupport.Edycja), new ActionDescriptor("wznow", "Wznów", CykliczneSupport.Edycja),
            new ActionDescriptor("przygotuj", "Przygotuj szkic teraz", CykliczneSupport.Edycja), new ActionDescriptor("wstrzymaj", "Wstrzymaj", CykliczneSupport.Edycja),
            new ActionDescriptor("edytuj", "Edytuj", CykliczneSupport.Edycja), new ActionDescriptor("pomin", "Pomiń termin", CykliczneSupport.Edycja),
            new ActionDescriptor("wlacz_automat", "Włącz automatyczne wystawianie", CykliczneSupport.Automat),
            new ActionDescriptor("wylacz_automat", "Wyłącz automatyczne wystawianie", CykliczneSupport.Edycja), new ActionDescriptor("usun", "Usuń", CykliczneSupport.Edycja),
        ]);
}

/// <summary>„Powtarzaj tę fakturę” na karcie faktury — dokłada się z zewnątrz, bez zmian w module faktur.</summary>
internal sealed class PowtarzanieFakturyActionProvider : IActionProvider<FakturaDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        yield return new ActionDefinition(
            new ResourceAction("powtarzaj", "cykliczne.akcja.powtarzaj", "GET", $"/api/v1/faktury-cykliczne/z-faktury/{resource.Id}"), CykliczneSupport.Edycja,
            resource.Rodzaj == nameof(RodzajFaktury.Podstawowa) && resource.Korekta is null ? null : "cykliczne.faktura_nie_do_powtarzania");
    }
}

internal sealed class PowtarzanieFakturyActionExtension : IActionResourceExtension
{
    public string ResourceCode => FakturySupport.TypZasobu;

    public IReadOnlyList<ActionDescriptor> Actions { get; } = [new("powtarzaj", "Powtarzaj tę fakturę", CykliczneSupport.Edycja)];
}
