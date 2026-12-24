using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir;

/// <summary>Zasoby układów interfejsu spisu z natury (ADR-062): lista spisów roku, nagłówek spisu i formularz pozycji.</summary>
public static class KpirSpisUklady
{
    public const string Lista = "kpir.spisy.lista";
    public const string Formularz = "kpir.spis.formularz";
    public const string Pozycja = "kpir.spis.pozycja";
}

/// <summary>
/// Słowniki spisu (przyczyny § 20, metody wyceny § 22) obowiązujące w dniu, dla którego budowane są metadane bieżącego żądania — z danych reguł,
/// nie z kodu. Ładuje je handler albo <see cref="IUkladZasob"/> przed wywołaniem synchronicznych dostawców metadanych.
/// </summary>
public sealed class KpirSpisKontekst(IRuleSetResolver reguly, TimeProvider time)
{
    public IReadOnlyList<PrzyczynaSpisuZNatury> Przyczyny { get; private set; } = [];

    public IReadOnlyList<MetodaWycenySpisu> Metody { get; private set; } = [];

    public DateOnly NaDzien { get; private set; }

    public async Task<Result> ZaladujAsync(DateOnly? naDzien, CancellationToken cancellationToken)
    {
        NaDzien = KpirDaty.Dzien(naDzien, time);
        var slowniki = await SpisZNaturyKpirSupport.SlownikiAsync(reguly, NaDzien, cancellationToken).ConfigureAwait(false);
        if (slowniki.IsFailure)
        {
            Przyczyny = [];
            Metody = [];
            return slowniki.Error;
        }

        Przyczyny = slowniki.Value.Przyczyny;
        Metody = slowniki.Value.Metody;
        return Result.Success();
    }
}

/// <summary>Pola nagłówka spisu (§ 21 ust. 1) — nazwy zgodne z <see cref="DaneSpisuZNaturyDto"/>, ograniczenia zgodne z domeną.</summary>
internal sealed class SpisZNaturyFormularzMetadataProvider(KpirSpisKontekst kontekst) : IFieldMetadataProvider<DaneSpisuZNaturyDto>
{
    private const string Naglowek = "kpir.spis.sekcja.naglowek";
    private const string Wycena = "kpir.spis.sekcja.wycena";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DaneSpisuZNaturyDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var edytowalne = context.Permissions.Has("kpir.spis");
        IReadOnlyList<FieldOption> przyczyny = [.. kontekst.Przyczyny.Select(p => new FieldOption(p.Kod, $"kpir.przyczyna_spisu.{p.Kod}"))];
        return
        [
            new("przyczyna", FieldTypes.Enum, "kpir.spis.pole.przyczyna", 10, Naglowek, Required: true, Options: przyczyny, Editable: edytowalne),
            new("dataSpisu", FieldTypes.Date, "kpir.spis.pole.data_spisu", 20, Naglowek, Required: true, Editable: edytowalne),
            new("wlasciciel", FieldTypes.Text, "kpir.spis.pole.wlasciciel", 30, Naglowek, Required: true, MaxLength: SpisZNatury.MaksymalnaDlugoscWlasciciela, Editable: edytowalne),
            new("wskaznikKosztowUbocznychProc", FieldTypes.DecimalNumber, "kpir.spis.pole.wskaznik_kosztow_ubocznych", 40, Wycena, Min: 0m, Max: 100m, Editable: edytowalne),
            new("pomniejszenieArt22p", FieldTypes.Money, "kpir.spis.pole.pomniejszenie_art22p", 50, Wycena, Min: 0m, Editable: edytowalne, HasDefault: true),
            new("pomniejszenieNieuregulowane", FieldTypes.Money, "kpir.spis.pole.pomniejszenie_nieuregulowane", 60, Wycena, Min: 0m, Editable: edytowalne, HasDefault: true),
            new("uwagi", FieldTypes.Textarea, "kpir.spis.pole.uwagi", 70, Naglowek, MaxLength: SpisZNatury.MaksymalnaDlugoscUwag, Editable: edytowalne),
        ];
    }
}

/// <summary>
/// Pola pozycji spisu (§ 21 ust. 2–3, § 22): towar obcy bez wyceny i z właścicielem, towar własny z metodą wyceny; cena zakupu i koszt materiałów
/// widoczne dla metod, które ich wymagają (flagi metod z danych reguł).
/// </summary>
internal sealed class PozycjaSpisuFormularzMetadataProvider(KpirSpisKontekst kontekst) : IFieldMetadataProvider<DanePozycjiSpisuDto>
{
    private const string Sekcja = "kpir.spis.sekcja.pozycja";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DanePozycjiSpisuDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var edytowalne = context.Permissions.Has("kpir.spis");
        var obcy = new FieldCondition("obcy", "eq", ["true"]);
        var wlasny = new FieldCondition("obcy", "ne", ["true"]);
        IReadOnlyList<string> zCenaZakupu = [.. kontekst.Metody.Where(m => m.WymagaCenyZakupu).Select(m => m.Kod)];
        IReadOnlyList<string> zMaterialami = [.. kontekst.Metody.Where(m => m.WymagaKosztuMaterialow).Select(m => m.Kod)];

        yield return new("opis", FieldTypes.Text, "kpir.spis.pole.opis", 10, Sekcja, Required: true, MaxLength: SpisZNatury.MaksymalnaDlugoscOpisu, Editable: edytowalne);
        yield return new("jednostkaMiary", FieldTypes.Text, "kpir.spis.pole.jednostka_miary", 20, Sekcja, Required: true, MaxLength: SpisZNatury.MaksymalnaDlugoscJednostki, Editable: edytowalne);
        yield return new("ilosc", FieldTypes.DecimalNumber, "kpir.spis.pole.ilosc", 30, Sekcja, Required: true, Min: 0m, Max: SpisZNatury.MaksymalnaIlosc, Editable: edytowalne);
        yield return new("obcy", FieldTypes.Boolean, "kpir.spis.pole.obcy", 40, Sekcja, Editable: edytowalne, HasDefault: true);
        yield return new("wlasciciel", FieldTypes.Text, "kpir.spis.pole.wlasciciel_towaru", 50, Sekcja, MaxLength: SpisZNatury.MaksymalnaDlugoscWlasciciela, Editable: edytowalne, VisibleWhen: obcy, RequiredWhen: obcy);
        yield return new("pozaZakladem", FieldTypes.Boolean, "kpir.spis.pole.poza_zakladem", 60, Sekcja, Editable: edytowalne, HasDefault: true);
        yield return new(
            "metodaWyceny", FieldTypes.Enum, "kpir.spis.pole.metoda_wyceny", 70, Sekcja, Options: [.. kontekst.Metody.Select(m => new FieldOption(m.Kod, $"kpir.metoda_wyceny.{m.Kod}"))],
            Editable: edytowalne, VisibleWhen: wlasny, RequiredWhen: wlasny);
        yield return new("cena", FieldTypes.Money, "kpir.spis.pole.cena", 80, Sekcja, Min: 0m, Editable: edytowalne, VisibleWhen: wlasny, RequiredWhen: wlasny);
        if (zCenaZakupu.Count > 0)
        {
            var warunek = new FieldCondition("metodaWyceny", "in", zCenaZakupu);
            yield return new("cenaZakupu", FieldTypes.Money, "kpir.spis.pole.cena_zakupu", 90, Sekcja, Min: 0m, Editable: edytowalne, VisibleWhen: warunek, RequiredWhen: warunek);
        }

        if (zMaterialami.Count > 0)
        {
            var warunek = new FieldCondition("metodaWyceny", "in", zMaterialami);
            yield return new("kosztMaterialow", FieldTypes.Money, "kpir.spis.pole.koszt_materialow", 100, Sekcja, Min: 0m, Editable: edytowalne, VisibleWhen: warunek, RequiredWhen: warunek);
        }
    }
}

/// <summary>Kolumny listy spisów roku (<c>GET /kpir/spisy?rok=</c>); lista jest zwracana w kolejności dat, więc kolumny nie są sortowalne.</summary>
internal sealed class SpisyZNaturyListMetadataProvider : IListMetadataProvider<SpisZNaturyPodsumowanieDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("dataSpisu", "kpir.spis.pole.data_spisu", FieldTypes.Date, 10),
            new("przyczynaEtykieta", "kpir.spis.pole.przyczyna", FieldTypes.Text, 20),
            new("status", "kpir.spis.kolumna.status", FieldTypes.Enum, 30,
                Options: [new("Roboczy", "kpir.spis.status.roboczy"), new("Zatwierdzony", "kpir.spis.status.zatwierdzony")]),
            new("liczbaPozycji", "kpir.spis.kolumna.liczba_pozycji", FieldTypes.DecimalNumber, 40),
            new("wartoscSpisu", "kpir.spis.kolumna.wartosc_spisu", FieldTypes.Money, 50),
        ],
        [new("rok", "kpir.filtr.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class SpisZNaturyFormularzUklad(FormMetadataCatalog katalog, KpirSpisKontekst kontekst) : FormularzUkladZasob<DaneSpisuZNaturyDto>(katalog)
{
    public override string Klucz => KpirSpisUklady.Formularz;

    public override string Nazwa => "Spis z natury — nagłówek";

    public override string WymaganeUprawnienie => "kpir.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => kontekst.ZaladujAsync(null, cancellationToken);
}

internal sealed class PozycjaSpisuFormularzUklad(FormMetadataCatalog katalog, KpirSpisKontekst kontekst) : FormularzUkladZasob<DanePozycjiSpisuDto>(katalog)
{
    public override string Klucz => KpirSpisUklady.Pozycja;

    public override string Nazwa => "Spis z natury — pozycja";

    public override string WymaganeUprawnienie => "kpir.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => kontekst.ZaladujAsync(null, cancellationToken);
}

internal sealed class SpisyZNaturyListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<SpisZNaturyPodsumowanieDto>(katalog)
{
    public override string Klucz => KpirSpisUklady.Lista;

    public override string Nazwa => "Spisy z natury — lista";

    public override string WymaganeUprawnienie => "kpir.odczyt";
}

/// <summary>Metadane formularza spisu: nagłówek i pozycja (każde z układem użytkownika/firmy) wg słowników obowiązujących w dniu spisu.</summary>
public sealed record SpisZNaturyMetadaneFormularza(
    DateOnly NaDzien, IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad, IReadOnlyList<FieldMetadata> PolaPozycji, UkladZastosowanyDto? UkladPozycji);

public sealed record PrzyczynaSpisuDto(string Kod, string Etykieta, string Jednostka);

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzaSpisuKpir(DateOnly? NaDzien) : IQuery<SpisZNaturyMetadaneFormularza>, ITenantScoped;

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record MetadaneListySpisowKpir : IQuery<ListMetadata>, ITenantScoped;

/// <summary>Przyczyny sporządzenia spisu (§ 20) obowiązujące w danym dniu (domyślnie dziś) — słownik z danych reguł.</summary>
[RequiresPermission("kpir.odczyt")]
public sealed record PrzyczynySpisuKpir(DateOnly? NaDzien) : IQuery<IReadOnlyList<PrzyczynaSpisuDto>>, ITenantScoped;

public sealed class MetadaneFormularzaSpisuKpirValidator : AbstractValidator<MetadaneFormularzaSpisuKpir>
{
    public MetadaneFormularzaSpisuKpirValidator() =>
        RuleFor(x => x.NaDzien).Must(KpirDaty.WZakresie).WithErrorCode("kpir.data").WithMessage("Data poza zakresem 2000–2200.");
}

public sealed class PrzyczynySpisuKpirValidator : AbstractValidator<PrzyczynySpisuKpir>
{
    public PrzyczynySpisuKpirValidator() =>
        RuleFor(x => x.NaDzien).Must(KpirDaty.WZakresie).WithErrorCode("kpir.data").WithMessage("Data poza zakresem 2000–2200.");
}

internal sealed class MetadaneFormularzaSpisuKpirHandler(KpirSpisKontekst kontekst, FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneFormularzaSpisuKpir, Result<SpisZNaturyMetadaneFormularza>>
{
    public async Task<Result<SpisZNaturyMetadaneFormularza>> Handle(MetadaneFormularzaSpisuKpir request, CancellationToken cancellationToken)
    {
        var zaladowano = await kontekst.ZaladujAsync(request.NaDzien, cancellationToken).ConfigureAwait(false);
        if (zaladowano.IsFailure)
        {
            return zaladowano.Error;
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            KpirSpisUklady.Formularz, katalog.Fields(new FormMetadataContext<DaneSpisuZNaturyDto>(null, context)), cancellationToken).ConfigureAwait(false);
        var (polaPozycji, ukladPozycji) = await uklady.ZastosujFormularzAsync(
            KpirSpisUklady.Pozycja, katalog.Fields(new FormMetadataContext<DanePozycjiSpisuDto>(null, context)), cancellationToken).ConfigureAwait(false);
        return new SpisZNaturyMetadaneFormularza(kontekst.NaDzien, pola, uklad, polaPozycji, ukladPozycji);
    }
}

internal sealed class MetadaneListySpisowKpirHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListySpisowKpir, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListySpisowKpir request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return await uklady.ZastosujListeAsync(
            KpirSpisUklady.Lista, katalog.List<SpisZNaturyPodsumowanieDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>())), cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class PrzyczynySpisuKpirHandler(IRuleSetResolver reguly, ITranslator translator, TimeProvider time)
    : IRequestHandler<PrzyczynySpisuKpir, Result<IReadOnlyList<PrzyczynaSpisuDto>>>
{
    public async Task<Result<IReadOnlyList<PrzyczynaSpisuDto>>> Handle(PrzyczynySpisuKpir request, CancellationToken cancellationToken)
    {
        var slowniki = await SpisZNaturyKpirSupport.SlownikiAsync(reguly, KpirDaty.Dzien(request.NaDzien, time), cancellationToken).ConfigureAwait(false);
        return slowniki.IsFailure
            ? slowniki.Error
            : Result<IReadOnlyList<PrzyczynaSpisuDto>>.Success(
                [.. slowniki.Value.Przyczyny.Select(p => new PrzyczynaSpisuDto(p.Kod, translator.T($"kpir.przyczyna_spisu.{p.Kod}"), p.Jednostka))]);
    }
}

/// <summary>Akcje spisu wg stanu: roboczy — edycja, usunięcie, zatwierdzenie; zatwierdzony — otwarcie i wpis do księgi (gdy jeszcze niewpisany).</summary>
internal sealed class SpisZNaturyActionProvider : IActionProvider<SpisZNaturyDto>
{
    public IEnumerable<ActionDefinition> GetActions(SpisZNaturyDto s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var baza = $"/api/v1/kpir/spisy/{s.Id}";
        if (s.Status == nameof(StatusSpisuZNatury.Roboczy))
        {
            yield return new ActionDefinition(new ResourceAction("edytuj", "kpir.spis.akcja.edytuj", "PUT", baza), "kpir.spis");
            yield return new ActionDefinition(new ResourceAction("usun", "kpir.spis.akcja.usun", "DELETE", baza, Confirm: "kpir.spis.akcja.usun_potwierdz"), "kpir.spis");
            yield return new ActionDefinition(new ResourceAction("zatwierdz", "kpir.spis.akcja.zatwierdz", "POST", $"{baza}/zatwierdz"), "kpir.spis");
            yield break;
        }

        var wpisany = s.WpisKpirId is null ? null : "kpir.spis_wpisany";
        yield return new ActionDefinition(new ResourceAction("otworz", "kpir.spis.akcja.otworz", "POST", $"{baza}/otworz"), "kpir.spis", wpisany);
        yield return new ActionDefinition(new ResourceAction("wpisz-do-ksiegi", "kpir.spis.akcja.wpisz_do_ksiegi", "POST", $"{baza}/wpisz-do-ksiegi"), "kpir.spis", wpisany);
    }
}

internal sealed class SpisZNaturyActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        SpisZNaturyKpirSupport.TypZasobu, "Spis z natury", typeof(SpisZNaturyDto), r => ((SpisZNaturyDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "kpir.spis"),
            new ActionDescriptor("usun", "Usuń", "kpir.spis"),
            new ActionDescriptor("zatwierdz", "Zatwierdź", "kpir.spis"),
            new ActionDescriptor("otworz", "Otwórz do zmian", "kpir.spis"),
            new ActionDescriptor("wpisz-do-ksiegi", "Wpisz do księgi", "kpir.spis"),
        ]);
}

/// <summary>Pozycje menu ekranów spisów, roku podatkowego i JPK_PKPIR (grupa „Księgowość”, za księgą).</summary>
internal sealed class KpirSpisyNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("kpir-spisy", "Spisy z natury", "/kpir/spisy", "inventory", "kpir.odczyt", 11, "Księgowość"),
        new("kpir-rok", "Rok podatkowy KPiR", "/kpir/rok", "event", "kpir.odczyt", 12, "Księgowość"),
        new("kpir-jpk", "JPK_PKPIR", "/kpir/jpk", "description", "jpk.odczyt", 13, "Księgowość"),
    ];
}
