using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Application.Wyciagi.Parowanie;

/// <summary>Zasoby układów interfejsu parowania (ADR-062).</summary>
public static class ParowanieUklady
{
    public const string Transakcje = "wyciagi.transakcje";
    public const string Dopasowanie = "wyciagi.dopasowanie";
    public const string Ustawienia = "wyciagi.parowanie_ustawienia";
}

internal sealed class TransakcjaBankowaListMetadataProvider : IListMetadataProvider<TransakcjaBankowaDto>
{
    private static readonly IReadOnlyList<FieldOption> Kierunki = [new("wplyw", "wyciagi.kierunek.wplyw"), new("wydatek", "wyciagi.kierunek.wydatek")];

    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("dataKsiegowania", "wyciagi.pole.data", FieldTypes.Date, 10),
            new("kwota", "wyciagi.pole.kwota", FieldTypes.Money, 20),
            new("waluta", "wyciagi.pole.waluta", FieldTypes.Text, 30),
            new("kontrahentNazwa", "wyciagi.pole.kontrahent", FieldTypes.Text, 40),
            new("kontrahentIbanMaskowany", "wyciagi.pole.rachunek_kontrahenta", FieldTypes.Text, 50),
            new("tytul", "wyciagi.pole.tytul", FieldTypes.Text, 60),
            new("stan", "wyciagi.pole.stan", FieldTypes.Enum, 70, Options: RozrachunkiPola.Opcje<StanTransakcji>("wyciagi.stan")),
            new("powodPominiecia", "wyciagi.pole.powod", FieldTypes.Text, 80),
        ],
        [
            new("stan", "wyciagi.pole.stan", FieldTypes.Enum, RozrachunkiPola.Opcje<StanTransakcji>("wyciagi.stan")),
            new("kierunek", "wyciagi.pole.kierunek", FieldTypes.Enum, Kierunki),
            new("dataOd", "wyciagi.filtr.od", FieldTypes.Date),
            new("dataDo", "wyciagi.filtr.do", FieldTypes.Date),
            new("q", "wyciagi.filtr.q", FieldTypes.Text),
        ],
        []);
}

/// <summary>Pola dopasowania ręcznego; rozrachunki wybiera się z listy obok formularza.</summary>
internal sealed class DopasowanieFormularz(IEnumerable<ICelDopasowania> cele) : IFieldMetadataProvider<DopasowanieDane>
{
    private const string Sekcja = "wyciagi.sekcja.dopasowanie";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DopasowanieDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has(ParowanieSupport.Uprawnienie);
        var opcje = cele.Where(c => c.Kod != "platnosc" && (c.Uprawnienie is not { } u || context.Permissions.Has(u))).OrderBy(c => c.Kolejnosc).Select(c => new FieldOption(c.Kod, $"wyciagi.cel.{c.Kod}")).ToList();
        var rozrachunki = new FieldCondition("cel", "eq", [RozrachunkiCel.KodCelu]);
        var wplata = new FieldCondition("cel", "ne", [RozrachunkiCel.KodCelu]);
        var zus = new FieldCondition("cel", "eq", ["zus"]);
        return
        [
            new("cel", FieldTypes.Enum, "wyciagi.pole.cel", 10, Sekcja, Required: true, Options: opcje, Editable: e),
            new("kontrahentId", FieldTypes.Lookup, "wyciagi.pole.kontrahent_kartoteka", 20, Sekcja, LookupSource: ZakupFieldMetadataProvider.LookupKontrahent, Editable: e, VisibleWhen: rozrachunki),
            new("automatycznie", FieldTypes.Boolean, "wyciagi.pole.automatycznie", 30, Sekcja, Editable: e, VisibleWhen: rozrachunki),
            new("kurs", FieldTypes.DecimalNumber, "wyciagi.pole.kurs", 40, Sekcja, Min: 0.000001m, Max: Platnosc.MaksymalnyKurs, Editable: e, VisibleWhen: rozrachunki),
            new("okres", FieldTypes.Text, "wyciagi.pole.okres", 50, Sekcja, MaxLength: DopasowanieTransakcji.MaksymalnaDlugoscOkresu, Editable: e, VisibleWhen: wplata),
            new("rodzaj", FieldTypes.Enum, "wyciagi.pole.rodzaj_zus", 60, Sekcja, Options: RozrachunkiPola.Opcje<RodzajPlatnosciZus>("zus.rodzaj_platnosci"), Editable: e, VisibleWhen: zus),
            new("spoleczne", FieldTypes.Money, "zus.pole.spoleczne", 61, Sekcja, Min: 0m, Editable: e, VisibleWhen: zus),
            new("zdrowotna", FieldTypes.Money, "zus.pole.zdrowotna", 62, Sekcja, Min: 0m, Editable: e, VisibleWhen: zus),
            new("fundusze", FieldTypes.Money, "zus.pole.fundusze", 63, Sekcja, Min: 0m, Editable: e, VisibleWhen: zus),
            new("opis", FieldTypes.Text, "wyciagi.pole.opis", 70, Sekcja, MaxLength: Platnosc.MaksymalnaDlugoscOpisu, Editable: e),
        ];
    }
}

/// <summary>Pola wag i rozpoznawania wynikają z rejestru, więc reguła z pluginu ma swoje pole bez zmian w interfejsie.</summary>
internal sealed class UstawieniaParowaniaFormularz(IEnumerable<IMatchingRule> reguly, IEnumerable<ICelDopasowania> cele) : IFieldMetadataProvider<UstawieniaParowaniaDane>
{
    private const string Ogolne = "wyciagi.sekcja.ogolne";
    private const string Wagi = "wyciagi.sekcja.wagi";
    private const string Rozpoznawanie = "wyciagi.sekcja.rozpoznawanie";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<UstawieniaParowaniaDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has(ParowanieSupport.Uprawnienie);
        yield return new("autoAkceptacja", FieldTypes.Boolean, "wyciagi.pole.auto_akceptacja", 10, Ogolne, Editable: e);
        yield return new("prog", FieldTypes.DecimalNumber, "wyciagi.pole.prog", 20, Ogolne, Min: 0.5m, Max: 1m, Editable: e);
        yield return new("minimum", FieldTypes.DecimalNumber, "wyciagi.pole.minimum", 30, Ogolne, Min: 0m, Max: 1m, Editable: e);
        yield return new("tolerancjaDni", FieldTypes.WholeNumber, "wyciagi.pole.tolerancja_dni", 40, Ogolne, Min: 0m, Max: UstawieniaParowania.MaksymalnaTolerancjaDni, Editable: e);
        var rejestr = new RejestrParowania(reguly, cele);
        var kolejnosc = 100;
        foreach (var (kod, _) in rejestr.Wagi)
        {
            yield return new($"wagi.{kod}", FieldTypes.DecimalNumber, $"wyciagi.powod_dopasowania.{kod}", kolejnosc += 10, Wagi, Min: 0m, Max: 1m, Editable: e);
        }

        foreach (var cel in rejestr.Cele.Where(c => c.DomyslneRozpoznawanie is not null))
        {
            yield return new(
                $"rozpoznawanie.{cel.Kod}", FieldTypes.Text, $"wyciagi.cel.{cel.Kod}", kolejnosc += 10, Rozpoznawanie, MaxLength: UstawieniaParowania.MaksymalnaDlugoscRozpoznawania, Editable: e);
        }
    }
}

internal sealed class TransakcjeBankoweUklad(FormMetadataCatalog katalog) : ListaUkladZasob<TransakcjaBankowaDto>(katalog)
{
    public override string Klucz => ParowanieUklady.Transakcje;

    public override string Nazwa => "Transakcje bankowe — lista";

    public override string WymaganeUprawnienie => "wyciagi.odczyt";
}

internal sealed class DopasowanieUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<DopasowanieDane>(katalog)
{
    public override string Klucz => ParowanieUklady.Dopasowanie;

    public override string Nazwa => "Dopasowanie transakcji — formularz";

    public override string WymaganeUprawnienie => "wyciagi.odczyt";
}

internal sealed class UstawieniaParowaniaUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<UstawieniaParowaniaDane>(katalog)
{
    public override string Klucz => ParowanieUklady.Ustawienia;

    public override string Nazwa => "Ustawienia parowania — formularz";

    public override string WymaganeUprawnienie => "wyciagi.odczyt";
}

public sealed record ParowanieMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyTransakcji : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record MetadaneDopasowania : IQuery<ParowanieMetadaneFormularza>, ITenantScoped;

[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record MetadaneUstawienParowania : IQuery<ParowanieMetadaneFormularza>, ITenantScoped;

internal sealed class ParowanieMetadaneHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyTransakcji, Result<ListMetadata>>, IRequestHandler<MetadaneDopasowania, Result<ParowanieMetadaneFormularza>>,
        IRequestHandler<MetadaneUstawienParowania, Result<ParowanieMetadaneFormularza>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyTransakcji request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            ParowanieUklady.Transakcje, catalog.List<TransakcjaBankowaDto>(await RozrachunkiPola.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);

    public Task<Result<ParowanieMetadaneFormularza>> Handle(MetadaneDopasowania request, CancellationToken cancellationToken) =>
        FormularzAsync<DopasowanieDane>(ParowanieUklady.Dopasowanie, cancellationToken);

    public Task<Result<ParowanieMetadaneFormularza>> Handle(MetadaneUstawienParowania request, CancellationToken cancellationToken) =>
        FormularzAsync<UstawieniaParowaniaDane>(ParowanieUklady.Ustawienia, cancellationToken);

    private async Task<Result<ParowanieMetadaneFormularza>> FormularzAsync<T>(string klucz, CancellationToken ct)
        where T : class
    {
        var context = await RozrachunkiPola.KontekstAsync(permissions, ct).ConfigureAwait(false);
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(klucz, catalog.Fields(new FormMetadataContext<T>(null, context)), ct).ConfigureAwait(false);
        return new ParowanieMetadaneFormularza(pola, uklad);
    }
}

internal sealed class TransakcjaBankowaActionProvider : IActionProvider<TransakcjaParowaniaDto>
{
    public IEnumerable<ActionDefinition> GetActions(TransakcjaParowaniaDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var url = $"/api/v1/wyciagi/transakcje/{resource.Transakcja.Id}";
        var dopasowana = resource.Transakcja.Stan == nameof(StanTransakcji.Dopasowana) ? "wyciagi.juz_dopasowana" : null;
        yield return new ActionDefinition(new ResourceAction("dopasuj", "wyciagi.akcja.dopasuj", "POST", $"{url}/dopasuj"), ParowanieSupport.Uprawnienie, dopasowana);
        yield return new ActionDefinition(new ResourceAction("ignoruj", "wyciagi.akcja.ignoruj", "POST", $"{url}/ignoruj"), ParowanieSupport.Uprawnienie, dopasowana);
        yield return new ActionDefinition(
            new ResourceAction("cofnij", "wyciagi.akcja.cofnij", "DELETE", $"{url}/dopasowanie"), ParowanieSupport.Uprawnienie,
            resource.Transakcja.Stan == nameof(StanTransakcji.Nowa) ? "wyciagi.niedopasowana" : null);
    }
}

internal sealed class TransakcjaBankowaActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        ParowanieSupport.TypZasobu, "Transakcja bankowa", typeof(TransakcjaParowaniaDto), r => ((TransakcjaParowaniaDto)r).Transakcja.Id.ToString(),
        [
            new ActionDescriptor("dopasuj", "Dopasuj", ParowanieSupport.Uprawnienie), new ActionDescriptor("ignoruj", "Pomiń", ParowanieSupport.Uprawnienie),
            new ActionDescriptor("cofnij", "Cofnij dopasowanie", ParowanieSupport.Uprawnienie),
        ]);
}
