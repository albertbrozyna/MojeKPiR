using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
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
public sealed class ZakupSlownikiKontekst(IRuleSetResolver reguly, KategorieKosztowRejestr kategorie, DowodyWewnetrzne dowody, PrzypisaniaKosztow przypisania)
{
    /// <summary>Rodzaj dokumentu, dla którego budowany jest formularz; <c>null</c> — edytor układu (pola wszystkich rodzajów).</summary>
    public ITypDokumentuZakupu? Typ { get; private set; }

    public IReadOnlyList<FieldOption> RodzajeZagraniczne { get; private set; } = [];

    public IReadOnlyList<FieldOption> PrzyczynyKorekt { get; private set; } = [];

    public IReadOnlyList<PodstawaDowoduWewnetrznego> Podstawy { get; private set; } = [];

    public WymaganiaDowoduWewnetrznego? Wymagania { get; private set; }

    public IReadOnlyList<FieldOption> Kategorie { get; private set; } = [];

    public IReadOnlyList<FieldOption>? Stawki { get; private set; }

    /// <summary>Obiekty kosztu (np. pojazdy) i rodzaje wydatków z modułów, które je dostarczają.</summary>
    public IReadOnlyList<FieldOption> ObiektyKosztu { get; private set; } = [];

    public IReadOnlyList<FieldOption> WydatkiObiektow { get; private set; } = [];

    public async Task ZaladujAsync(DateOnly? naDzien, IReadOnlyCollection<string> uzyteKategorie, ITypDokumentuZakupu? typ, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uzyteKategorie);
        Typ = typ;
        var dzien = naDzien ?? kategorie.Dzis;
        var zestaw = await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false);
        RodzajeZagraniczne = [.. ZakupyZagraniczne.Rodzaje(zestaw).Select(r => new FieldOption(r.Kod, $"zakup.zagraniczny.{r.Kod}"))];
        var przyczyny = zestaw.Get(KorektaRuleKeys.Przyczyny);
        PrzyczynyKorekt = przyczyny.IsSuccess ? [.. przyczyny.Value.Select(p => new FieldOption(p.Kod, $"faktura.przyczyna_korekty.{p.Kod}"))] : [];
        (Podstawy, Wymagania) = await dowody.SlownikAsync(dzien, cancellationToken).ConfigureAwait(false);
        var stawki = zestaw.Get(RuleKeys.VatStawki);
        Stawki = stawki.IsSuccess ? [.. stawki.Value.Select(s => new FieldOption(s, $"faktura.stawka.{s}"))] : null;
        (ObiektyKosztu, WydatkiObiektow) = await przypisania.SlownikAsync(dzien, cancellationToken).ConfigureAwait(false);
        var wszystkie = await kategorie.WszystkieAsync(dzien, cancellationToken).ConfigureAwait(false);
        Kategorie = wszystkie.IsSuccess
            ? [.. wszystkie.Value.Where(k => k.Aktywna || uzyteKategorie.Contains(k.Kod)).Select(k => new FieldOption(k.Kod, k.Nazwa))]
            : [];
    }
}

internal sealed class ZakupFieldMetadataProvider(ZakupSlownikiKontekst slowniki, IEnumerable<Rozrachunki.FormaPlatnosci> formy) : IFieldMetadataProvider<DokumentZakupuDto>
{
    private const string KorygowanyId = "korekta.korygowanyId";
    private const string Podstawa = "dowodWewnetrzny.podstawa";
    private const string SekcjaKorekta = "faktura.sekcja.korekta";
    private const string SekcjaDowod = "zakup.sekcja.dowod_wewnetrzny";
    private const string Naglowek = "zakup.sekcja.dokument";
    private const string Dostawca = "zakup.sekcja.dostawca";
    private const string Waluta = "faktura.sekcja.waluta";
    private const string Platnosc = "faktura.sekcja.platnosc";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DokumentZakupuDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("zakupy.edycja") && context.Resource is null or { Szkic: true };
        var typ = slowniki.Typ;
        var korekta = typ is null or { CzyKorekta: true };
        var dowod = typ is null or { CzyDowodWewnetrzny: true };
        var wlasny = typ is { CzyDowodWewnetrzny: true };

        // Dane dostawcy i waluta korekty dokumentu z programu pochodzą z dokumentu pierwotnego.
        FieldCondition? spozaProgramu = typ is { CzyKorekta: true } ? new(KorygowanyId, "eq", [string.Empty]) : null;
        IEnumerable<FieldMetadata> pola =
        [
            .. wlasny && context.Resource is null or { Szkic: true, DowodWewnetrzny: not null }
                ? (FieldMetadata[])[]
                : [new("numerObcy", FieldTypes.Text, wlasny ? "zakup.pole.numer_wlasny" : "zakup.pole.numer_obcy", 10, Naglowek, Required: !wlasny, MaxLength: DokumentZakupu.MaksymalnaDlugoscNumeru, Editable: e && !wlasny)],
            new("kontrahentId", FieldTypes.Lookup, "zakup.pole.dostawca", 20, Dostawca, Required: !wlasny, LookupSource: LookupKontrahent, Editable: e, VisibleWhen: spozaProgramu),
            new("dataWystawienia", FieldTypes.Date, "faktura.pole.data_wystawienia", 30, Naglowek, Required: true, Editable: e),
            new("dataSprzedazy", FieldTypes.Date, "faktura.pole.data_sprzedazy", 40, Naglowek, Editable: e),
            new("rodzajZagraniczny", FieldTypes.Enum, "zakup.pole.rodzaj_zagraniczny", 45, Naglowek, Options: slowniki.RodzajeZagraniczne, Editable: e,
                Visible: typ is null or { CzyZagraniczny: true }, VisibleWhen: spozaProgramu),
            new("dataWplywu", FieldTypes.Date, "zakup.pole.data_wplywu", 50, Naglowek, Required: typ is { CzyKorekta: true }, Editable: e, Visible: !wlasny),
            new("numerKsef", FieldTypes.Text, "zakup.pole.numer_ksef", 60, Naglowek, MaxLength: DokumentZakupu.MaksymalnaDlugoscNumeruKsef, Editable: e, Visible: !wlasny),
            new("waluta", FieldTypes.Text, "faktura.pole.waluta", 70, Waluta, MaxLength: 3, Pattern: "^[A-Z]{3}$", Editable: e, HasDefault: true, VisibleWhen: spozaProgramu),
            new("kursReczny", FieldTypes.DecimalNumber, "faktura.pole.kurs_reczny", 80, Waluta, Min: 0.000001m, Max: KursFaktury.MaksymalnyKurs, Editable: e, VisibleWhen: spozaProgramu),
            new("kursUzasadnienie", FieldTypes.Text, "faktura.pole.kurs_uzasadnienie", 90, Waluta, MaxLength: KursFaktury.MaksymalnaDlugoscUzasadnienia, Editable: e,
                VisibleWhen: new FieldCondition("kursReczny", "notEmpty")),
            new("terminPlatnosci", FieldTypes.Date, "faktura.pole.termin_platnosci", 100, Platnosc, Editable: e),
            new("mechanizmPodzielonejPlatnosci", FieldTypes.Boolean, "faktura.pole.mpp", 105, Platnosc, Editable: e, HasDefault: true, Visible: typ is null or { CzyZVat: true, CzyDowodWewnetrzny: false }),
            new("sprzedawcaKasowy", FieldTypes.Boolean, "zakup.pole.sprzedawca_kasowy", 107, Platnosc, Editable: e, HasDefault: true, Visible: typ is null or { CzyZVat: true, CzyDowodWewnetrzny: false }),
            new("zaplaconoDnia", FieldTypes.Date, "zakup.pole.zaplacono_dnia", 108, Platnosc, Editable: e, Visible: typ is null or { CzyKorekta: false, CzyDowodWewnetrzny: false }),
            new("formaZaplaty", FieldTypes.Enum, "zakup.pole.forma_zaplaty", 109, Platnosc, Options: Rozrachunki.RozrachunkiPola.Formy(formy, doWyboru: true), Editable: e,
                Visible: typ is null or { CzyKorekta: false, CzyDowodWewnetrzny: false }, VisibleWhen: new FieldCondition("zaplaconoDnia", "notEmpty")),
            new("uwagi", FieldTypes.Textarea, "faktura.pole.uwagi", 110, Platnosc, MaxLength: Faktura.MaksymalnaDlugoscUwag, Editable: e),
        ];
        return pola.Concat(korekta ? PolaKorekty(e) : []).Concat(dowod ? PolaDowodu(e) : []);
    }

    /// <summary>Klucz źródła referencji zgodny z celami pól własnych — interfejs podpowiada po nazwie.</summary>
    internal const string LookupKontrahent = "kontrahent";

    private IEnumerable<FieldMetadata> PolaKorekty(bool e)
    {
        var spoza = new FieldCondition(KorygowanyId, "eq", [string.Empty]);
        return
        [
            new(KorygowanyId, FieldTypes.Lookup, "zakup.pole.korygowany", 2, SekcjaKorekta, LookupSource: ZakupPolaWlasne.EntityType, Editable: e),
            new("korekta.korygowanyNumer", FieldTypes.Text, "zakup.pole.korygowany_numer", 3, SekcjaKorekta, MaxLength: DokumentZakupu.MaksymalnaDlugoscNumeru, Editable: e,
                VisibleWhen: spoza, RequiredWhen: spoza),
            new("korekta.korygowanaData", FieldTypes.Date, "zakup.pole.korygowana_data", 4, SekcjaKorekta, Editable: e, VisibleWhen: spoza, RequiredWhen: spoza),
            new("korekta.przyczynaKod", FieldTypes.Enum, "faktura.pole.przyczyna_korekty", 5, SekcjaKorekta, Required: true, Options: slowniki.PrzyczynyKorekt, Editable: e),
            new("korekta.przyczynaOpis", FieldTypes.Text, "faktura.pole.przyczyna_korekty_opis", 6, SekcjaKorekta, MaxLength: Faktura.MaksymalnaDlugoscPrzyczyny, Editable: e),
        ];
    }

    private IEnumerable<FieldMetadata> PolaDowodu(bool e)
    {
        yield return new(Podstawa, FieldTypes.Enum, "zakup.pole.podstawa_dowodu", 200, SekcjaDowod, Required: true, Editable: e,
            Options: [.. slowniki.Podstawy.Select(p => new FieldOption(p.Kod, $"kpir.dowod_wewnetrzny.{p.Kod}"))]);
        if (slowniki.Wymagania is not { } wymagania)
        {
            yield break;
        }

        var wg = slowniki.Podstawy.Select(p => (p.Kod, Dane: wymagania.Wymagane(p))).ToList();
        var kolejnosc = 200;
        foreach (var klucz in wg.SelectMany(x => x.Dane).Distinct(StringComparer.Ordinal))
        {
            var warunek = new FieldCondition(Podstawa, "in", [.. wg.Where(x => x.Dane.Contains(klucz)).Select(x => x.Kod)]);
            yield return new($"dowodWewnetrzny.dane.{klucz}", FieldTypes.Text, $"kpir.dowod_pole.{klucz}", ++kolejnosc, SekcjaDowod,
                MaxLength: DowodWewnetrzny.MaksymalnaDlugoscDanej, Editable: e, VisibleWhen: warunek, RequiredWhen: warunek);
        }
    }
}

internal sealed class PozycjaZakupuFieldMetadataProvider(ZakupSlownikiKontekst slowniki) : IFieldMetadataProvider<PozycjaZakupuFormularz>
{
    private const string Sekcja = "zakup.sekcja.pozycja";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PozycjaZakupuFormularz> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("zakupy.edycja");
        var typ = slowniki.Typ;
        var min = typ is { CzyKorekta: true } ? -Faktura.MaksymalnaKwota : 0m;
        var zVat = typ is null or { CzyZVat: true };
        var zIloscia = typ is null or { CzyDowodWewnetrzny: true };
        var zObiektem = typ is null || slowniki.ObiektyKosztu.Count > 0;
        var wybranyObiekt = new FieldCondition("przypisanie.obiektId", "notEmpty");
        return
        [
            new("opis", FieldTypes.Text, "zakup.pozycja.opis", 10, Sekcja, Required: true, MaxLength: DokumentZakupu.MaksymalnaDlugoscOpisu, Editable: e),
            new("kategoria", FieldTypes.Enum, "zakup.pozycja.kategoria", 20, Sekcja, Required: true, Options: slowniki.Kategorie, Editable: e),
            new("netto", FieldTypes.DecimalNumber, "zakup.pozycja.netto", 30, Sekcja, Required: true, Min: min, Max: Faktura.MaksymalnaKwota, Editable: e),
            slowniki.Stawki is { } stawki
                ? new("stawkaVat", FieldTypes.Enum, "faktura.pozycja.stawka", 40, Sekcja, Options: stawki, Editable: e, Visible: zVat)
                : new("stawkaVat", FieldTypes.Text, "faktura.pozycja.stawka", 40, Sekcja, MaxLength: Faktura.MaksymalnaDlugoscStawki, Editable: e, Visible: zVat),
            new("vat", FieldTypes.DecimalNumber, "zakup.pozycja.vat", 50, Sekcja, Min: min, Max: Faktura.MaksymalnaKwota, Editable: e, Visible: zVat),
            new("procentVat", FieldTypes.DecimalNumber, "zakup.pozycja.procent_vat", 60, Sekcja, Min: 0m, Max: 100m, Editable: e, Visible: zVat),
            new("procentKup", FieldTypes.DecimalNumber, "zakup.pozycja.procent_kup", 70, Sekcja, Min: 0m, Max: 100m, Editable: e),
            .. zObiektem
                ? (FieldMetadata[])[
                    new("przypisanie.obiektId", FieldTypes.Enum, "zakup.pozycja.obiekt_kosztu", 25, Sekcja, Options: slowniki.ObiektyKosztu, Editable: e),
                    new("przypisanie.wydatek", FieldTypes.Enum, "zakup.pozycja.rodzaj_wydatku", 26, Sekcja, Options: slowniki.WydatkiObiektow, Editable: e,
                        VisibleWhen: wybranyObiekt, RequiredWhen: wybranyObiekt)]
                : [],
            .. zIloscia
                ? (FieldMetadata[])[
                    new("ilosc", FieldTypes.DecimalNumber, "zakup.pozycja.ilosc", 22, Sekcja, Min: 0.000001m, Max: Faktura.MaksymalnaKwota, Editable: e),
                    new("jednostka", FieldTypes.Text, "zakup.pozycja.jednostka", 24, Sekcja, MaxLength: DokumentZakupu.MaksymalnaDlugoscJednostki, Editable: e),
                    new("cenaJednostkowa", FieldTypes.DecimalNumber, "zakup.pozycja.cena_jednostkowa", 26, Sekcja, Min: 0m, Max: Faktura.MaksymalnaKwota, Editable: e)]
                : [],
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

internal sealed class ZakupFormularzUklad(FormMetadataCatalog katalog, ICustomFieldsService poleWlasne, ZakupSlownikiKontekst slowniki) : FormularzUkladZasob<DokumentZakupuDto>(katalog)
{
    public override string Klucz => ZakupUklady.Formularz;

    public override string Nazwa => "Dokument zakupu — formularz";

    public override string WymaganeUprawnienie => "zakupy.odczyt";

    protected override async Task PrzygotujAsync(CancellationToken cancellationToken)
    {
        await slowniki.ZaladujAsync(null, [], null, cancellationToken).ConfigureAwait(false);
        await poleWlasne.PreloadAsync(ZakupPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class ZakupPozycjaUklad(FormMetadataCatalog katalog, ZakupSlownikiKontekst slowniki) : FormularzUkladZasob<PozycjaZakupuFormularz>(katalog)
{
    public override string Klucz => ZakupUklady.Pozycja;

    public override string Nazwa => "Dokument zakupu — pozycja";

    public override string WymaganeUprawnienie => "zakupy.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => slowniki.ZaladujAsync(null, [], null, cancellationToken);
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
public sealed record MetadaneFormularzaZakupu(Guid? Id, DateOnly? NaDzien, string? Typ = null) : IQuery<ZakupMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneFormularzaZakupuHandler(
    IDokumentZakupuRepository zakupy, ICurrentPermissions permissions, FormMetadataCatalog catalog, ICustomFieldsService poleWlasne, ZakupSlownikiKontekst slowniki, IUkladyUiApplier uklady,
    RejestrTypowDokumentow typy)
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

        if (ZakupySupport.Typ(typy, zasob?.TypDokumentu ?? request.Typ ?? FakturaZakupuTypDokumentu.KodTypu) is not { } typ)
        {
            return ZakupySupport.NieznanyTyp;
        }

        await slowniki.ZaladujAsync(dzien, [.. zasob?.Pozycje.Select(p => p.Kategoria) ?? []], typ, cancellationToken).ConfigureAwait(false);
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
