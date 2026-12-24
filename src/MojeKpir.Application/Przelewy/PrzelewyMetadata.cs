using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Przelewy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Przelewy;

/// <summary>Zasoby układów interfejsu przelewów (ADR-062).</summary>
public static class PrzelewyUklady
{
    public const string Lista = "przelewy.lista";
    public const string Paczka = "przelewy.paczka";
    public const string Pozycja = "przelewy.pozycja";
    public const string Ustawienia = "przelewy.ustawienia";
}

internal sealed class PaczkaPrzelewowListMetadataProvider : IListMetadataProvider<PaczkaPrzelewowDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("dataRealizacji", "przelewy.pole.data_realizacji", FieldTypes.Date, 10, Sortable: true, SortKey: "dataRealizacji"),
            new("nazwa", "przelewy.pole.nazwa", FieldTypes.Text, 20),
            new("liczbaPozycji", "przelewy.pole.liczba", FieldTypes.WholeNumber, 30),
            new("suma", "przelewy.pole.suma", FieldTypes.Money, 40, Sortable: true, SortKey: "suma"),
            new("stan", "przelewy.pole.stan", FieldTypes.Enum, 50, Options: RozrachunkiPola.Opcje<StanPaczki>("przelewy.stan")),
            new("dataZaplaty", "przelewy.pole.data_zaplaty", FieldTypes.Date, 60),
        ],
        [
            new("stan", "przelewy.pole.stan", FieldTypes.Enum, RozrachunkiPola.Opcje<StanPaczki>("przelewy.stan")),
            new("dataOd", "przelewy.filtr.od", FieldTypes.Date),
            new("dataDo", "przelewy.filtr.do", FieldTypes.Date),
            new("q", "przelewy.filtr.q", FieldTypes.Text),
        ],
        ["dataRealizacji", "suma", "utworzonoO"]);
}

/// <summary>Nagłówek paczki; listę rachunków firmy dokłada zapytanie, bo pochodzi z bazy.</summary>
internal sealed class PaczkaFormularz(RejestrFormatowPaczek formaty) : IFieldMetadataProvider<PaczkaDane>
{
    public const string Rachunek = "rachunekFirmyId";
    private const string Sekcja = "przelewy.sekcja.paczka";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PaczkaDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("przelewy.przygotuj");
        return
        [
            new("nazwa", FieldTypes.Text, "przelewy.pole.nazwa", 10, Sekcja, MaxLength: PaczkaPrzelewow.MaksymalnaDlugoscNazwy, Editable: e),
            new(Rachunek, FieldTypes.Enum, "przelewy.pole.rachunek_firmy", 20, Sekcja, Options: [], Editable: e, HasDefault: true),
            new("dataRealizacji", FieldTypes.Date, "przelewy.pole.data_realizacji", 30, Sekcja, Editable: e, HasDefault: true),
            new("format", FieldTypes.Enum, "przelewy.pole.format", 40, Sekcja, Options: PrzelewyPola.Formaty(formaty), Editable: e, HasDefault: true),
        ];
    }
}

internal static class PrzelewyPola
{
    public static IReadOnlyList<FieldOption> Formaty(RejestrFormatowPaczek formaty) => [.. formaty.Wszystkie.Select(f => new FieldOption(f.Kod, $"przelewy.format.{f.Kod}"))];
}

/// <summary>Jeden przelew. Rozrachunek wybiera się z listy obok, a rachunki — z kartoteki jego kontrahenta.</summary>
internal sealed class PozycjaPaczkiFormularz(RejestrRodzajowPrzelewow rodzaje) : IFieldMetadataProvider<PozycjaPaczkiDane>
{
    public const string Symbol = "symbol";
    private const string Sekcja = "przelewy.sekcja.przelew";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PozycjaPaczkiDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("przelewy.przygotuj");
        var rozrachunek = new FieldCondition("rodzaj", "eq", [RodzajPrzelewu.Rozrachunek]);
        var publiczny = new FieldCondition("rodzaj", "in", [RodzajPrzelewu.Podatek, RodzajPrzelewu.Zus]);
        var podatek = new FieldCondition("rodzaj", "eq", [RodzajPrzelewu.Podatek]);
        var mpp = new FieldCondition("mpp", "eq", ["true"]);
        return
        [
            new("rodzaj", FieldTypes.Enum, "przelewy.pole.rodzaj", 10, Sekcja, Required: true, Options: [.. rodzaje.Wszystkie.Select(r => new FieldOption(r.Kod, $"przelewy.rodzaj.{r.Kod}"))], Editable: e),
            new("rachunekKontrahentaId", FieldTypes.Enum, "przelewy.pole.rachunek_odbiorcy", 20, Sekcja, Options: [], Editable: e, VisibleWhen: rozrachunek),
            new(Symbol, FieldTypes.Enum, "przelewy.pole.symbol", 30, Sekcja, Options: [], Editable: e, VisibleWhen: podatek, RequiredWhen: podatek),
            new("okres", FieldTypes.Text, "przelewy.pole.okres", 40, Sekcja, MaxLength: 7, Pattern: "^\\d{4}-(0[1-9]|1[0-2]|Q[1-4])$", Editable: e, VisibleWhen: publiczny, RequiredWhen: publiczny),
            new("kwota", FieldTypes.Money, "przelewy.pole.kwota", 50, Sekcja, Min: 0.01m, Max: PozycjaPaczki.MaksymalnaKwota, Editable: e, RequiredWhen: publiczny),
            new("tytul", FieldTypes.Text, "przelewy.pole.tytul", 60, Sekcja, MaxLength: PozycjaPaczki.MaksymalnaDlugoscTytulu, Editable: e),
            new("mpp", FieldTypes.Boolean, "przelewy.pole.mpp", 70, Sekcja, Editable: e, VisibleWhen: rozrachunek),
            new("kwotaVat", FieldTypes.Money, "przelewy.pole.kwota_vat", 80, Sekcja, Min: 0.01m, Editable: e, VisibleWhen: mpp),
            new("numerDokumentu", FieldTypes.Text, "przelewy.pole.numer_dokumentu", 90, Sekcja, MaxLength: PozycjaPaczki.MaksymalnaDlugoscNumeru, Editable: e, VisibleWhen: mpp),
        ];
    }
}

/// <summary>Pola wag wynikają z rejestru sprawdzeń, więc reguła z pluginu ma swoje pole bez zmian w interfejsie.</summary>
internal sealed class UstawieniaPrzelewowFormularz(RejestrSprawdzen sprawdzenia, RejestrFormatowPaczek formaty) : IFieldMetadataProvider<UstawieniaPrzelewowDane>
{
    private const string Ogolne = "przelewy.sekcja.ogolne";
    private const string Wagi = "przelewy.sekcja.wagi";

    private static readonly IReadOnlyList<FieldOption> Poziomy =
    [
        new(nameof(PoziomSprawdzenia.Ostrzezenie), "przelewy.poziom.Ostrzezenie"), new(nameof(PoziomSprawdzenia.Blad), "przelewy.poziom.Blad"),
    ];

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<UstawieniaPrzelewowDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("przelewy.ustawienia");
        yield return new("weryfikacjaObowiazkowa", FieldTypes.Boolean, "przelewy.pole.weryfikacja_obowiazkowa", 10, Ogolne, Editable: e);
        yield return new("rejestrujPlatnosci", FieldTypes.Boolean, "przelewy.pole.rejestruj_platnosci", 20, Ogolne, Editable: e);
        yield return new("dniNowegoRachunku", FieldTypes.WholeNumber, "przelewy.pole.dni_nowego_rachunku", 30, Ogolne, Min: 1m, Max: UstawieniaPrzelewow.MaksymalnieDniNowegoRachunku, Editable: e);
        yield return new("domyslnyFormat", FieldTypes.Enum, "przelewy.pole.domyslny_format", 40, Ogolne, Options: PrzelewyPola.Formaty(formaty), Editable: e);
        yield return new("rachunekZus", FieldTypes.Iban, "przelewy.pole.rachunek_zus", 50, Ogolne, Editable: e);
        var kolejnosc = 100;
        foreach (var kod in sprawdzenia.Regulowane)
        {
            yield return new($"poziomy.{kod.Kod}", FieldTypes.Enum, $"przelewy.waga.{kod.Kod}", kolejnosc += 10, Wagi, Options: Poziomy, Editable: e);
        }
    }
}

internal sealed class PaczkiPrzelewowUklad(FormMetadataCatalog katalog) : ListaUkladZasob<PaczkaPrzelewowDto>(katalog)
{
    public override string Klucz => PrzelewyUklady.Lista;

    public override string Nazwa => "Paczki przelewów — lista";

    public override string WymaganeUprawnienie => "przelewy.odczyt";
}

internal sealed class PaczkaPrzelewowUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<PaczkaDane>(katalog)
{
    public override string Klucz => PrzelewyUklady.Paczka;

    public override string Nazwa => "Paczka przelewów — formularz";

    public override string WymaganeUprawnienie => "przelewy.odczyt";
}

internal sealed class PozycjaPaczkiUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<PozycjaPaczkiDane>(katalog)
{
    public override string Klucz => PrzelewyUklady.Pozycja;

    public override string Nazwa => "Przelew w paczce — formularz";

    public override string WymaganeUprawnienie => "przelewy.odczyt";
}

internal sealed class UstawieniaPrzelewowUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<UstawieniaPrzelewowDane>(katalog)
{
    public override string Klucz => PrzelewyUklady.Ustawienia;

    public override string Nazwa => "Ustawienia przelewów — formularz";

    public override string WymaganeUprawnienie => "przelewy.odczyt";
}

public sealed record PrzelewyMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

[RequiresPermission("przelewy.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyPaczek : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("przelewy.odczyt")]
[AllowApiKey]
public sealed record MetadanePaczki : IQuery<PrzelewyMetadaneFormularza>, ITenantScoped;

[RequiresPermission("przelewy.odczyt")]
[AllowApiKey]
public sealed record MetadanePozycjiPaczki : IQuery<PrzelewyMetadaneFormularza>, ITenantScoped;

[RequiresPermission("przelewy.odczyt")]
[AllowApiKey]
public sealed record MetadaneUstawienPrzelewow : IQuery<PrzelewyMetadaneFormularza>, ITenantScoped;

internal sealed class PrzelewyMetadaneHandler(
    ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady, IRachunekFirmyRepository rachunki, IRuleSetResolver reguly, IBusinessCalendar kalendarz)
    : IRequestHandler<MetadaneListyPaczek, Result<ListMetadata>>, IRequestHandler<MetadanePaczki, Result<PrzelewyMetadaneFormularza>>,
        IRequestHandler<MetadanePozycjiPaczki, Result<PrzelewyMetadaneFormularza>>, IRequestHandler<MetadaneUstawienPrzelewow, Result<PrzelewyMetadaneFormularza>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyPaczek request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            PrzelewyUklady.Lista, catalog.List<PaczkaPrzelewowDto>(await RozrachunkiPola.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);

    public async Task<Result<PrzelewyMetadaneFormularza>> Handle(MetadanePaczki request, CancellationToken cancellationToken)
    {
        var opcje = (await rachunki.ListAsync(cancellationToken).ConfigureAwait(false)).Where(r => r.Waluta == Faktura.WalutaKrajowa && !r.RachunekVat).OrderByDescending(r => r.Domyslny)
            .Select(r => new FieldOption(r.Id.Value.ToString(), r.NazwaBanku is null ? r.IbanMaskowany : $"{r.NazwaBanku} {r.IbanMaskowany}")).ToList();
        return await FormularzAsync<PaczkaDane>(PrzelewyUklady.Paczka, p => p.Name == PaczkaFormularz.Rachunek ? p with { Options = opcje } : p, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PrzelewyMetadaneFormularza>> Handle(MetadanePozycjiPaczki request, CancellationToken cancellationToken)
    {
        var zasady = (await reguly.ForAsync(kalendarz.Today(), cancellationToken).ConfigureAwait(false)).Get(PrzelewyRuleKeys.Publiczne);
        IReadOnlyList<FieldOption> opcje = zasady.IsFailure ? [] : [.. zasady.Value.Zobowiazania.Select(z => new FieldOption(z.Kod, $"przelewy.symbol.{z.Kod}"))];
        return await FormularzAsync<PozycjaPaczkiDane>(PrzelewyUklady.Pozycja, p => p.Name == PozycjaPaczkiFormularz.Symbol ? p with { Options = opcje } : p, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<PrzelewyMetadaneFormularza>> Handle(MetadaneUstawienPrzelewow request, CancellationToken cancellationToken) =>
        FormularzAsync<UstawieniaPrzelewowDane>(PrzelewyUklady.Ustawienia, p => p, cancellationToken);

    private async Task<Result<PrzelewyMetadaneFormularza>> FormularzAsync<T>(string klucz, Func<FieldMetadata, FieldMetadata> uzupelnij, CancellationToken ct)
        where T : class
    {
        var context = await RozrachunkiPola.KontekstAsync(permissions, ct).ConfigureAwait(false);
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(klucz, [.. catalog.Fields(new FormMetadataContext<T>(null, context)).Select(uzupelnij)], ct).ConfigureAwait(false);
        return new PrzelewyMetadaneFormularza(pola, uklad);
    }
}

internal sealed class PaczkaPrzelewowActionProvider : IActionProvider<PaczkaPrzelewowDto>
{
    public IEnumerable<ActionDefinition> GetActions(PaczkaPrzelewowDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var url = $"/api/v1/paczki-przelewow/{resource.Id}";
        var otwarta = resource.Stan is nameof(StanPaczki.Robocza) or nameof(StanPaczki.Zweryfikowana) ? null : "przelewy.niezmienna";
        var plik = resource.Stan is nameof(StanPaczki.Wygenerowana) or nameof(StanPaczki.Zrealizowana) ? null : "przelewy.bez_pliku";
        yield return new ActionDefinition(new ResourceAction("edytuj", "przelewy.akcja.edytuj", "PUT", url), "przelewy.przygotuj", otwarta);
        yield return new ActionDefinition(new ResourceAction("weryfikuj", "przelewy.akcja.weryfikuj", "POST", $"{url}/weryfikuj"), "przelewy.przygotuj", otwarta);

        // Adres jest wzorcem: ryzyko akceptuje się osobno dla każdego przelewu.
        yield return new ActionDefinition(
            new ResourceAction("akceptuj_ryzyko", "przelewy.akcja.akceptuj_ryzyko", "POST", $"{url}/pozycje/{{pozycjaId}}/akceptuj-ryzyko"), "przelewy.akceptuj-ryzyko",
            otwarta ?? (resource.Pozycje.Any(p => p.DoAkceptacji) ? null : "przelewy.nic_do_akceptacji"));
        yield return new ActionDefinition(
            new ResourceAction("generuj", "przelewy.akcja.generuj", "POST", $"{url}/generuj"), "przelewy.generuj", resource.Stan == nameof(StanPaczki.Zweryfikowana) ? null : "przelewy.niezweryfikowana");
        yield return new ActionDefinition(new ResourceAction("plik", "przelewy.akcja.plik", "GET", $"{url}/plik"), "przelewy.generuj", plik);
        yield return new ActionDefinition(
            new ResourceAction("zrealizowana", "przelewy.akcja.zrealizowana", "POST", $"{url}/zrealizowana"), "przelewy.przygotuj",
            resource.Stan == nameof(StanPaczki.Wygenerowana) ? null : "przelewy.bez_pliku");
        yield return new ActionDefinition(
            new ResourceAction("anuluj", "przelewy.akcja.anuluj", "POST", $"{url}/anuluj"), "przelewy.przygotuj",
            resource.Stan is nameof(StanPaczki.Zrealizowana) or nameof(StanPaczki.Anulowana) ? "przelewy.niezmienna" : null);
    }
}

internal sealed class PaczkaPrzelewowActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        PrzelewySupport.TypZasobu, "Paczka przelewów", typeof(PaczkaPrzelewowDto), r => ((PaczkaPrzelewowDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "przelewy.przygotuj"), new ActionDescriptor("weryfikuj", "Sprawdź", "przelewy.przygotuj"),
            new ActionDescriptor("akceptuj_ryzyko", "Zaakceptuj ryzyko", "przelewy.akceptuj-ryzyko"),
            new ActionDescriptor("generuj", "Utwórz plik", "przelewy.generuj"), new ActionDescriptor("plik", "Pobierz plik", "przelewy.generuj"),
            new ActionDescriptor("zrealizowana", "Oznacz jako zrealizowaną", "przelewy.przygotuj"), new ActionDescriptor("anuluj", "Anuluj", "przelewy.przygotuj"),
        ]);
}
