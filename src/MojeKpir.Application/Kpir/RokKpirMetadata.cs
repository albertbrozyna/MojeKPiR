using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir;

/// <summary>Zasoby układów interfejsu roku podatkowego księgi (ADR-062): formularz zamknięcia roku i wynik dochodu rocznego.</summary>
public static class RokKpirUklady
{
    public const string Zamkniecie = "kpir.rok.zamkniecie";
    public const string Dochod = "kpir.rok.dochod";
}

/// <summary>Model formularza roku: parametry obliczenia dochodu (<c>GET kpir/dochod</c>) i zamknięcia roku (<c>POST kpir/lata/{rok}/zamknij</c>).</summary>
public sealed record ZamkniecieRokuKpirFormularz(int Rok, bool BezSpisu, decimal? WynagrodzeniaWNaturze);

/// <summary>
/// Pola formularza roku. Rok i wynagrodzenia w naturze służą też do obliczenia dochodu (wystarcza <c>kpir.odczyt</c>);
/// „bez spisu” dotyczy wyłącznie zamknięcia (<c>kpir.okresy</c>) — jego edytowalność oznacza w SPA prawo zamknięcia roku.
/// Zakresy zgodne z <see cref="ZamknijRokKpirValidator"/> i <see cref="DochodRocznyKpirQueryValidator"/>.
/// </summary>
internal sealed class ZamkniecieRokuFormularzMetadataProvider : IFieldMetadataProvider<ZamkniecieRokuKpirFormularz>
{
    private const string Sekcja = "kpir.rok.sekcja.parametry";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ZamkniecieRokuKpirFormularz> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var odczyt = context.Permissions.Has("kpir.odczyt");
        return
        [
            new("rok", FieldTypes.DecimalNumber, "kpir.rok.pole.rok", 10, Sekcja, Required: true, Min: 2000m, Max: 2200m, Editable: odczyt),
            new("wynagrodzeniaWNaturze", FieldTypes.Money, "kpir.rok.pole.wynagrodzenia_w_naturze", 20, Sekcja, Min: 0m, Max: WpisKpir.MaksymalnaKwota, Editable: odczyt),
            new("bezSpisu", FieldTypes.Boolean, "kpir.rok.pole.bez_spisu", 30, Sekcja, Editable: context.Permissions.Has("kpir.okresy"), HasDefault: true),
        ];
    }
}

/// <summary>Wynik dochodu rocznego (<see cref="DochodRocznyKpirDto"/>, objaśnienie 22 wzoru) jako formularz tylko do odczytu; remanenty jako pola zagnieżdżone.</summary>
internal sealed class DochodRocznyMetadataProvider : IFieldMetadataProvider<DochodRocznyKpirDto>
{
    private const string Przychody = "kpir.rok.sekcja.przychody";
    private const string Koszty = "kpir.rok.sekcja.koszty";
    private const string Wynik = "kpir.rok.sekcja.wynik";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DochodRocznyKpirDto> context) =>
    [
        new("rok", FieldTypes.DecimalNumber, "kpir.rok.pole.rok", 10, Przychody, Editable: false),
        new("liczbaZapisow", FieldTypes.DecimalNumber, "kpir.rok.pole.liczba_zapisow", 20, Przychody, Editable: false),
        new("przychod", FieldTypes.Money, "kpir.rok.pole.przychod", 30, Przychody, Editable: false),
        new("remanentPoczatkowy.wartosc", FieldTypes.Money, "kpir.rok.pole.remanent_poczatkowy", 40, Koszty, Editable: false),
        new("zakupTowarow", FieldTypes.Money, "kpir.rok.pole.zakup_towarow", 50, Koszty, Editable: false),
        new("kosztyUboczne", FieldTypes.Money, "kpir.rok.pole.koszty_uboczne", 60, Koszty, Editable: false),
        new("remanentKoncowy.wartosc", FieldTypes.Money, "kpir.rok.pole.remanent_koncowy", 70, Koszty, Editable: false),
        new("wydatki", FieldTypes.Money, "kpir.rok.pole.wydatki", 80, Koszty, Editable: false),
        new("wynagrodzeniaWNaturze", FieldTypes.Money, "kpir.rok.pole.wynagrodzenia_w_naturze", 90, Koszty, Editable: false),
        new("wskaznikKosztowUbocznychProc", FieldTypes.DecimalNumber, "kpir.rok.pole.wskaznik_kosztow_ubocznych", 100, Koszty, Editable: false),
        new("kosztyUzyskaniaPrzychodu", FieldTypes.Money, "kpir.rok.pole.koszty_uzyskania", 110, Wynik, Editable: false),
        new("dochod", FieldTypes.Money, "kpir.rok.pole.dochod", 120, Wynik, Editable: false),
        new("brakSpisuPoczatkowego", FieldTypes.Boolean, "kpir.rok.pole.brak_spisu_poczatkowego", 130, Wynik, Editable: false),
        new("brakSpisuKoncowego", FieldTypes.Boolean, "kpir.rok.pole.brak_spisu_koncowego", 140, Wynik, Editable: false),
    ];
}

internal sealed class ZamkniecieRokuFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<ZamkniecieRokuKpirFormularz>(katalog)
{
    public override string Klucz => RokKpirUklady.Zamkniecie;

    public override string Nazwa => "KPiR — rok podatkowy (dochód i zamknięcie)";

    public override string WymaganeUprawnienie => "kpir.odczyt";
}

internal sealed class DochodRocznyUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<DochodRocznyKpirDto>(katalog)
{
    public override string Klucz => RokKpirUklady.Dochod;

    public override string Nazwa => "KPiR — dochód roczny";

    public override string WymaganeUprawnienie => "kpir.odczyt";
}

public sealed record RokKpirMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record MetadaneZamknieciaRokuKpir : IQuery<RokKpirMetadaneFormularza>, ITenantScoped;

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record MetadaneDochoduRocznegoKpir : IQuery<RokKpirMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneZamknieciaRokuKpirHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneZamknieciaRokuKpir, Result<RokKpirMetadaneFormularza>>
{
    public async Task<Result<RokKpirMetadaneFormularza>> Handle(MetadaneZamknieciaRokuKpir request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            RokKpirUklady.Zamkniecie, katalog.Fields(new FormMetadataContext<ZamkniecieRokuKpirFormularz>(null, context)), cancellationToken).ConfigureAwait(false);
        return new RokKpirMetadaneFormularza(pola, uklad);
    }
}

internal sealed class MetadaneDochoduRocznegoKpirHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneDochoduRocznegoKpir, Result<RokKpirMetadaneFormularza>>
{
    public async Task<Result<RokKpirMetadaneFormularza>> Handle(MetadaneDochoduRocznegoKpir request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            RokKpirUklady.Dochod, katalog.Fields(new FormMetadataContext<DochodRocznyKpirDto>(null, context)), cancellationToken).ConfigureAwait(false);
        return new RokKpirMetadaneFormularza(pola, uklad);
    }
}
