using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Adopcja pól własnych przez fakturę (wzorzec: docs/CUSTOM-FIELDS.md). Kolumna JSONB: <c>FakturaCustomFieldsConfiguration</c>.</summary>
internal static class FakturaPolaWlasne
{
    public const string EntityType = FakturySupport.TypZasobu;
}

internal sealed class FakturaCustomFieldsHost : ICustomFieldsHost
{
    public string EntityType => FakturaPolaWlasne.EntityType;

    public string DisplayName => "Faktura";

    public Type EntityClrType => typeof(Faktura);

    public string WritePermission => "faktury.edycja";
}

internal sealed class FakturaReferenceTarget(IFakturaRepository faktury) : ICustomFieldReferenceTarget
{
    public string EntityType => FakturaPolaWlasne.EntityType;

    public async Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        await faktury.GetAsync(new FakturaId(id), cancellationToken).ConfigureAwait(false) is not null;
}

internal sealed class FakturaCustomFieldsFormMetadata(ICustomFieldsService service, CustomFieldRegistry registry) : IFieldMetadataProvider<FakturaDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<FakturaDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return CustomFieldsMetadata.Fields(registry.Host(FakturaPolaWlasne.EntityType)!, service, registry, context.Permissions, context.Resource is null or { Szkic: true });
    }
}

internal sealed class FakturaCustomFieldsListMetadata(ICustomFieldsService service, CustomFieldRegistry registry) : IListMetadataProvider<FakturaDto>
{
    public ListMetadata Get(ActionContext permissions) => CustomFieldsMetadata.List(registry.Host(FakturaPolaWlasne.EntityType)!, service, registry);
}

/// <summary>Zasoby układów interfejsu faktury (ADR-062): lista, formularz nagłówka, formularz pozycji.</summary>
public static class FakturaUklady
{
    public const string Lista = "faktura.lista";
    public const string Formularz = "faktura.formularz";
    public const string Pozycja = "faktura.pozycja";
    public const string Korekta = "faktura.korekta";
    public const string Zaliczka = "faktura.zaliczka";

    /// <summary>Układ formularza właściwy dla dokumentu.</summary>
    internal static string Dla(FakturaDto? f) => f switch
    {
        { Korekta: not null } => Korekta,
        { Rodzaj: nameof(RodzajFaktury.Zaliczkowa) } => Zaliczka,
        _ => Formularz,
    };
}

/// <summary>Model pola pozycji faktury (zasób metadanych formularza pozycji; nazwy zgodne z <see cref="PozycjaFakturyDane"/>).</summary>
public sealed record PozycjaFakturyFormularz;

/// <summary>Słowniki formularza z reguł na dzień (stawki, podstawy zwolnień, metody) — brak reguły = pole tekstowe bez opcji, nigdy wartości z kodu.</summary>
public sealed class FakturaSlownikiKontekst(IRuleSetResolver reguly, Firmy.StawkiRyczaltu stawkiRyczaltu, TimeProvider time)
{
    /// <summary>Stawki ryczałtu; <c>null</c>, gdy firma nie jest na ryczałcie.</summary>
    public IReadOnlyList<FieldOption>? StawkiRyczaltu { get; private set; }

    public IReadOnlyList<FieldOption>? Stawki { get; private set; }

    public IReadOnlyList<FieldOption>? Podstawy { get; private set; }

    public IReadOnlyList<FieldOption>? MetodySumowania { get; private set; }

    public IReadOnlyList<FieldOption>? PrzyczynyKorekt { get; private set; }

    public async Task ZaladujAsync(DateOnly? naDzien, CancellationToken cancellationToken)
    {
        var dzien = naDzien ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        StawkiRyczaltu = await stawkiRyczaltu.OpcjeAsync(dzien, cancellationToken).ConfigureAwait(false);
        var przyczyny = (await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false)).Get(KorektaRuleKeys.Przyczyny);
        PrzyczynyKorekt = przyczyny.IsSuccess ? [.. przyczyny.Value.Select(p => new FieldOption(p.Kod, $"faktura.przyczyna_korekty.{p.Kod}"))] : null;
        var r = await FakturySupport.RegulyAsync(reguly, dzien, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            Stawki = Podstawy = MetodySumowania = null;
            return;
        }

        var (zasady, stawki, podstawy) = r.Value;
        Stawki = [.. stawki.Select(s => new FieldOption(s, $"faktura.stawka.{s}"))];
        Podstawy = [.. podstawy.Select(p => new FieldOption(p.Kod, $"faktura.podstawa_zwolnienia.{p.Kod}"))];
        MetodySumowania = [.. zasady.MetodyVatDozwolone.Select(m => new FieldOption(m, $"faktura.metoda_sumowania.{m}"))];
    }
}

/// <summary>Pola nagłówka faktury — nazwy zgodne z <see cref="FakturaDane"/>; edycja tylko szkicu i z uprawnieniem <c>faktury.edycja</c>.</summary>
internal sealed class FakturaFieldMetadataProvider(FakturaSlownikiKontekst slowniki) : IFieldMetadataProvider<FakturaDto>
{
    private const string Naglowek = "faktura.sekcja.naglowek";
    private const string Nabywca = "faktura.sekcja.nabywca";
    private const string Podatek = "faktura.sekcja.podatek";
    private const string Platnosc = "faktura.sekcja.platnosc";
    private const string Waluta = "faktura.sekcja.waluta";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<FakturaDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("faktury.edycja") && context.Resource is null or { Szkic: true };
        var zwolnienieWidoczne = new FieldCondition("podstawaZwolnieniaKod", "notEmpty");
        return
        [
            new("dataWystawienia", FieldTypes.Date, "faktura.pole.data_wystawienia", 10, Naglowek, Required: true, Editable: e),
            new("dataSprzedazy", FieldTypes.Date, "faktura.pole.data_sprzedazy", 20, Naglowek, Editable: e),
            new("kontrahentId", FieldTypes.Lookup, "faktura.pole.kontrahent", 30, Nabywca, Required: true, LookupSource: ZakupFieldMetadataProvider.LookupKontrahent, Editable: e),
            new("metodaLiczenia", FieldTypes.Enum, "faktura.pole.metoda_liczenia", 40, Podatek, Required: true,
                Options: [new("OdNetto", "faktura.metoda_liczenia.OdNetto"), new("OdBrutto", "faktura.metoda_liczenia.OdBrutto")], Editable: e, HasDefault: true),
            slowniki.MetodySumowania is { } metody
                ? new("metodaSumowaniaVat", FieldTypes.Enum, "faktura.pole.metoda_sumowania", 50, Podatek, Options: metody, Editable: e, HasDefault: true)
                : new("metodaSumowaniaVat", FieldTypes.Text, "faktura.pole.metoda_sumowania", 50, Podatek, MaxLength: 16, Editable: e, HasDefault: true),
            new("mechanizmPodzielonejPlatnosci", FieldTypes.Boolean, "faktura.pole.mpp", 60, Podatek, Editable: e, HasDefault: true),
            slowniki.Podstawy is { } podstawy
                ? new("podstawaZwolnieniaKod", FieldTypes.Enum, "faktura.pole.podstawa_zwolnienia", 70, Podatek, Options: podstawy, Editable: e)
                : new("podstawaZwolnieniaKod", FieldTypes.Text, "faktura.pole.podstawa_zwolnienia", 70, Podatek, MaxLength: 32, Editable: e),
            new("podstawaZwolnieniaPrzepis", FieldTypes.Text, "faktura.pole.podstawa_zwolnienia_przepis", 80, Podatek,
                MaxLength: Faktura.MaksymalnaDlugoscPodstawy, Editable: e, VisibleWhen: zwolnienieWidoczne),
            new("waluta", FieldTypes.Text, "faktura.pole.waluta", 82, Waluta, MaxLength: 3, Pattern: "^[A-Z]{3}$", Editable: e && context.Resource?.Korekta is null, HasDefault: true),
            new("kursReczny", FieldTypes.DecimalNumber, "faktura.pole.kurs_reczny", 84, Waluta, Min: 0.000001m, Max: KursFaktury.MaksymalnyKurs,
                Editable: e && context.Resource?.Korekta is null),
            new("kursUzasadnienie", FieldTypes.Text, "faktura.pole.kurs_uzasadnienie", 86, Waluta, MaxLength: KursFaktury.MaksymalnaDlugoscUzasadnienia,
                Editable: e && context.Resource?.Korekta is null, VisibleWhen: new FieldCondition("kursReczny", "notEmpty")),
            new("terminPlatnosci", FieldTypes.Date, "faktura.pole.termin_platnosci", 90, Platnosc, Editable: e),
            new("uwagi", FieldTypes.Textarea, "faktura.pole.uwagi", 100, Platnosc, MaxLength: Faktura.MaksymalnaDlugoscUwag, Editable: e),
        ];
    }
}

/// <summary>Pola pozycji faktury (art. 106e ust. 1 pkt 7–12) — nazwy zgodne z <see cref="PozycjaFakturyDane"/>.</summary>
internal sealed class PozycjaFakturyFieldMetadataProvider(FakturaSlownikiKontekst slowniki) : IFieldMetadataProvider<PozycjaFakturyFormularz>
{
    private const string Sekcja = "faktura.sekcja.pozycja";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PozycjaFakturyFormularz> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("faktury.edycja");
        return
        [
            new("nazwa", FieldTypes.Text, "faktura.pozycja.nazwa", 10, Sekcja, Required: true, MaxLength: Faktura.MaksymalnaDlugoscPozycji, Editable: e),
            new("ilosc", FieldTypes.DecimalNumber, "faktura.pozycja.ilosc", 20, Sekcja, Required: true, Min: 0.0001m, Max: Faktura.MaksymalnaKwota, Editable: e),
            new("jednostka", FieldTypes.Text, "faktura.pozycja.jednostka", 30, Sekcja, MaxLength: Faktura.MaksymalnaDlugoscJednostki, Editable: e),
            new("cenaJednostkowa", FieldTypes.DecimalNumber, "faktura.pozycja.cena", 40, Sekcja, Required: true, Min: 0m, Max: Faktura.MaksymalnaKwota, Editable: e),
            slowniki.Stawki is { } stawki
                ? new("stawkaVat", FieldTypes.Enum, "faktura.pozycja.stawka", 50, Sekcja, Required: true, Options: stawki, Editable: e)
                : new("stawkaVat", FieldTypes.Text, "faktura.pozycja.stawka", 50, Sekcja, Required: true, MaxLength: Faktura.MaksymalnaDlugoscStawki, Editable: e),
            new("pkwiu", FieldTypes.Text, "faktura.pozycja.pkwiu", 60, Sekcja, MaxLength: 16, Pattern: "^[0-9.]{2,16}$", Editable: e),
            new("cn", FieldTypes.Text, "faktura.pozycja.cn", 65, Sekcja, MaxLength: Faktura.MaksymalnaDlugoscCn, Pattern: "^[0-9]{4,10}$", Editable: e),
            .. slowniki.StawkiRyczaltu is { } ryczalt
                ? (IEnumerable<FieldMetadata>)[new("stawkaRyczaltu", FieldTypes.Enum, "faktura.pozycja.stawka_ryczaltu", 55, Sekcja, Options: ryczalt, Editable: e)]
                : [],
        ];
    }
}

internal sealed class FakturaListMetadataProvider(RejestrTypowDokumentow typy) : IListMetadataProvider<FakturaDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("numer", "faktura.pole.numer", FieldTypes.Text, 10, Sortable: true, SortKey: "numer"),
            new("typDokumentu", "faktura.pole.typ", FieldTypes.Enum, 15, Options: [.. typy.Wszystkie.Where(t => AgregatyDokumentow.JestFaktura(t.Agregat)).Select(t => new FieldOption(t.Kod, t.NazwaKlucz))]),
            new("dataWystawienia", "faktura.pole.data_wystawienia", FieldTypes.Date, 20, Sortable: true, SortKey: "dataWystawienia"),
            new("nabywca.nazwa", "faktura.pole.nabywca", FieldTypes.Text, 30),
            new("nettoRazem", "faktura.pole.netto", FieldTypes.Money, 40),
            new("vatRazem", "faktura.pole.vat", FieldTypes.Money, 50),
            new("bruttoRazem", "faktura.pole.brutto", FieldTypes.Money, 60, Sortable: true, SortKey: "brutto"),
            new("waluta", "faktura.pole.waluta", FieldTypes.Text, 65),
            new("status", "faktura.pole.status", FieldTypes.Enum, 70,
                Options: [new("Szkic", "faktura.status.Szkic"), new("Wystawiona", "faktura.status.Wystawiona")]),
        ],
        [
            new("q", "faktura.filtr.q", FieldTypes.Text),
            new("status", "faktura.pole.status", FieldTypes.Enum, [new("Szkic", "faktura.status.Szkic"), new("Wystawiona", "faktura.status.Wystawiona")]),
            new("typ", "faktura.pole.typ", FieldTypes.Enum, [.. typy.Wszystkie.Where(t => AgregatyDokumentow.JestFaktura(t.Agregat)).Select(t => new FieldOption(t.Kod, t.NazwaKlucz))]),
            new("dataOd", "faktura.filtr.od", FieldTypes.Date),
            new("dataDo", "faktura.filtr.do", FieldTypes.Date),
        ],
        ["dataWystawienia", "numer", "brutto", "utworzono"]);
}

internal sealed class FakturaFormularzUklad(FormMetadataCatalog katalog, ICustomFieldsService poleWlasne, FakturaSlownikiKontekst slowniki)
    : FormularzUkladZasob<FakturaDto>(katalog)
{
    public override string Klucz => FakturaUklady.Formularz;

    public override string Nazwa => "Faktura — formularz";

    public override string WymaganeUprawnienie => "faktury.odczyt";

    protected override async Task PrzygotujAsync(CancellationToken cancellationToken)
    {
        await slowniki.ZaladujAsync(null, cancellationToken).ConfigureAwait(false);
        await poleWlasne.PreloadAsync(FakturaPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class FakturaPozycjaUklad(FormMetadataCatalog katalog, FakturaSlownikiKontekst slowniki) : FormularzUkladZasob<PozycjaFakturyFormularz>(katalog)
{
    public override string Klucz => FakturaUklady.Pozycja;

    public override string Nazwa => "Faktura — pozycja";

    public override string WymaganeUprawnienie => "faktury.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => slowniki.ZaladujAsync(null, cancellationToken);
}

internal sealed class FakturaListaUklad(FormMetadataCatalog katalog, ICustomFieldsService poleWlasne) : ListaUkladZasob<FakturaDto>(katalog)
{
    public override string Klucz => FakturaUklady.Lista;

    public override string Nazwa => "Faktury — lista";

    public override string WymaganeUprawnienie => "faktury.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => poleWlasne.PreloadAsync(FakturaPolaWlasne.EntityType, cancellationToken);
}

/// <summary>Co z katalogiem towarów i usług może zrobić użytkownik w edytorze pozycji; bez uprawnień fakturę wypełnia się ręcznie.</summary>
public sealed record KatalogNaFakturzeDostep(bool Wybor, bool Zapis);

public sealed record FakturaMetadaneFormularza(
    IReadOnlyList<FieldMetadata> Pola, IReadOnlyList<FieldMetadata> PolaPozycji, UkladZastosowanyDto? Uklad = null, KatalogNaFakturzeDostep? Katalog = null);

/// <summary>Metadane formularza faktury (nagłówek + pozycja); słowniki z reguł na dzień <paramref name="NaDzien"/> (domyślnie dziś lub dzień faktury).</summary>
[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzaFaktury(Guid? Id, DateOnly? NaDzien, string? Typ = null) : IQuery<FakturaMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneFormularzaFakturyHandler(
    IFakturaRepository faktury, ICurrentPermissions permissions, FormMetadataCatalog catalog, ICustomFieldsService poleWlasne, FakturaSlownikiKontekst slowniki,
    IUkladyUiApplier uklady, RejestrTypowDokumentow typy)
    : IRequestHandler<MetadaneFormularzaFaktury, Result<FakturaMetadaneFormularza>>
{
    public async Task<Result<FakturaMetadaneFormularza>> Handle(MetadaneFormularzaFaktury request, CancellationToken cancellationToken)
    {
        FakturaDto? zasob = null;
        var dzien = request.NaDzien;
        if (request.Id is { } id)
        {
            if (await faktury.GetAsync(new FakturaId(id), cancellationToken).ConfigureAwait(false) is not { } f)
            {
                return FakturySupport.NieIstnieje;
            }

            zasob = FakturaDto.Z(f);
            dzien ??= FakturySupport.DzienRegul(f.DataWystawienia, f.DataSprzedazy);
        }
        else if (FakturySupport.NowyTyp(typy, request.Typ) is not { } nowy)
        {
            return FakturySupport.NieznanyTyp;
        }
        else if (nowy.Rodzaj != RodzajFaktury.Podstawowa)
        {
            zasob = FakturaDto.Wzorzec(nowy.Typ.Kod, nowy.Rodzaj);
        }

        await slowniki.ZaladujAsync(dzien, cancellationToken).ConfigureAwait(false);
        await poleWlasne.PreloadAsync(FakturaPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            FakturaUklady.Dla(zasob), catalog.Fields(new FormMetadataContext<FakturaDto>(zasob, context)), cancellationToken).ConfigureAwait(false);
        var (polaPozycji, _) = await uklady.ZastosujFormularzAsync(
            FakturaUklady.Pozycja, catalog.Fields(new FormMetadataContext<PozycjaFakturyFormularz>(null, context)), cancellationToken).ConfigureAwait(false);
        if (zasob?.Korekta is not null)
        {
            polaPozycji = [.. polaPozycji.Select(p => p.Name == "ilosc" ? p with { Min = 0m } : p)];
        }

        if (zasob is { Szkic: false })
        {
            polaPozycji = [.. polaPozycji.Select(p => p with { Editable = false })];
        }

        // Formularz nowej pozycji katalogu czyta metadane katalogu, więc sam zapis bez odczytu nie wystarcza.
        var wybor = context.Has("katalog.odczyt");
        return new FakturaMetadaneFormularza(pola, polaPozycji, uklad, new KatalogNaFakturzeDostep(wybor, wybor && context.Has("katalog.edycja")));
    }
}

[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyFaktur : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneListyFakturHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, ICustomFieldsService poleWlasne, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyFaktur, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyFaktur request, CancellationToken cancellationToken)
    {
        await poleWlasne.PreloadAsync(FakturaPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return await uklady.ZastosujListeAsync(
            FakturaUklady.Lista, catalog.List<FakturaDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>())), cancellationToken).ConfigureAwait(false);
    }
}
