using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Extensions.Ui;

namespace MojeKpir.Application.Dodatki;

/// <summary>Uprawnienie rdzenia do rejestru ekranów dodatków; każdy ekran ma ponadto własne uprawnienie z deklaracji.</summary>
internal sealed class DodatkiPermissionProvider : IPermissionProvider
{
    public string Modul => "Dodatki";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("dodatki", "odczyt", "Podgląd ekranów dodatków (każdy ekran wymaga też własnego uprawnienia)"),
    ];
}

/// <summary>Pozycje menu ekranów dodatków (ADR-044): widoczne tylko z uprawnieniem ekranu.</summary>
internal sealed class DodatkiNavigationProvider(DodatkiRejestr rejestr) : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
        rejestr.Ekrany
            .Where(e => e.Ekran.Menu is not null)
            .Select(e => new NavigationItem($"dodatek:{e.Dodatek}:{e.Ekran.Id}", e.Ekran.Title, e.Sciezka, e.Ekran.Menu!.Icon, e.Ekran.Permission, e.Ekran.Menu.Order, e.Ekran.Menu.Group));
}

/// <summary>Zasób układu ekranu dodatku (ADR-062) — katalog pól z deklaracji, więc edytor układu działa bez kodu w dodatku.</summary>
internal sealed class EkranDodatkuUklad(EkranDodatku ekran, ITranslator? translator) : IUkladZasob
{
    public string Klucz => ekran.ZasobUkladu;

    public string Rodzaj => ekran.Ekran.Kind == AddonScreenKinds.List ? RodzajeUkladu.Lista : RodzajeUkladu.Formularz;

    public string Nazwa => translator?.Label(ekran.Ekran.Title) ?? ekran.Ekran.Title;

    public string WymaganeUprawnienie => ekran.Ekran.Permission;

    public Task<IReadOnlyList<UkladPoleKatalogDto>> KatalogAsync(ActionContext uprawnienia, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<UkladPoleKatalogDto>>([.. ekran.Ekran.Fields.Select(f => new UkladPoleKatalogDto(
            f.Name, translator?.Label(f.Label) ?? f.Label, f.Type, f.Required, !f.Required, f.Sortable, false))]);
}

/// <summary>Opis ekranu dla SPA (ogólna trasa <c>/dodatki/:dodatek/:ekran</c>); tytuł już przetłumaczony.</summary>
public sealed record EkranDodatkuDto(
    string Dodatek,
    string Ekran,
    string Rodzaj,
    string Tytul,
    string Sciezka,
    string DaneUrl,
    string MetadaneUrl,
    string ZasobUkladu,
    string? EkranFormularza,
    string? EkranListy,
    bool MozeZapisywac);

internal static class EkranyMapper
{
    public static EkranDodatkuDto Dto(EkranDodatku e, ITranslator translator, EffectivePermissions uprawnienia) => new(
        e.Dodatek,
        e.Ekran.Id,
        e.Ekran.Kind,
        translator.Label(e.Ekran.Title),
        e.Sciezka,
        "/api/v1/" + e.Ekran.DataEndpoint,
        $"/api/v1/dodatki/ekrany/{e.Dodatek}/{e.Ekran.Id}/" + (e.Ekran.Kind == AddonScreenKinds.List ? "metadane-listy" : "metadane-formularza"),
        e.ZasobUkladu,
        e.Ekran.FormScreen,
        e.Ekran.ListScreen,
        uprawnienia.Has(e.UprawnienieZapisu));

    public static async Task<Result<(EkranDodatku Ekran, EffectivePermissions Uprawnienia)>> DostepnyAsync(
        DodatkiRejestr rejestr, ICurrentPermissions permissions, string dodatek, string ekran, string rodzaj, CancellationToken cancellationToken)
    {
        var e = rejestr.Znajdz(dodatek, ekran);
        if (e is null || e.Ekran.Kind != rodzaj)
        {
            return Error.NotFound("dodatki.ekran_nie_istnieje", "Ekran dodatku nie istnieje.");
        }

        var uprawnienia = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return uprawnienia is null || !uprawnienia.Has(e.Ekran.Permission)
            ? Error.Forbidden("dodatki.brak_uprawnienia", "Brak uprawnienia do ekranu dodatku.")
            : (e, uprawnienia);
    }
}

/// <summary>Ekrany dodatków dostępne dla bieżącego użytkownika w bieżącej firmie (filtr uprawnień ekranów).</summary>
[RequiresPermission("dodatki.odczyt")]
public sealed record EkranyDodatkow : IQuery<IReadOnlyList<EkranDodatkuDto>>, ITenantScoped;

internal sealed class EkranyDodatkowHandler(DodatkiRejestr rejestr, ICurrentPermissions permissions, ITranslator translator)
    : IRequestHandler<EkranyDodatkow, Result<IReadOnlyList<EkranDodatkuDto>>>
{
    public async Task<Result<IReadOnlyList<EkranDodatkuDto>>> Handle(EkranyDodatkow request, CancellationToken cancellationToken)
    {
        var uprawnienia = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        if (uprawnienia is null)
        {
            return Result<IReadOnlyList<EkranDodatkuDto>>.Success([]);
        }

        return Result<IReadOnlyList<EkranDodatkuDto>>.Success([.. rejestr.Ekrany.Where(e => uprawnienia.Has(e.Ekran.Permission)).Select(e => EkranyMapper.Dto(e, translator, uprawnienia))]);
    }
}

/// <summary>Metadane formularza ekranu dodatku: pola z deklaracji (przetłumaczone), układ użytkownika/firmy i opis ekranu.</summary>
public sealed record FormularzDodatkuMetadane(EkranDodatkuDto Ekran, IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad = null);

[RequiresPermission("dodatki.odczyt")]
public sealed record MetadaneFormularzaDodatku(string Dodatek, string Ekran) : IQuery<FormularzDodatkuMetadane>, ITenantScoped;

internal sealed class MetadaneFormularzaDodatkuHandler(DodatkiRejestr rejestr, ICurrentPermissions permissions, ITranslator translator, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneFormularzaDodatku, Result<FormularzDodatkuMetadane>>
{
    public async Task<Result<FormularzDodatkuMetadane>> Handle(MetadaneFormularzaDodatku request, CancellationToken cancellationToken)
    {
        var dostep = await EkranyMapper.DostepnyAsync(rejestr, permissions, request.Dodatek, request.Ekran, AddonScreenKinds.Form, cancellationToken).ConfigureAwait(false);
        if (dostep.IsFailure)
        {
            return dostep.Error;
        }

        var (e, uprawnienia) = dostep.Value;
        var zapis = uprawnienia.Has(e.UprawnienieZapisu);
        var pola = e.Ekran.Fields
            .OrderBy(f => f.Order).ThenBy(f => f.Name, StringComparer.Ordinal)
            .Select(f => MetadataLocalizer.Localize(
                new FieldMetadata(
                    f.Name, f.Type, f.Label, f.Order, f.Section, f.Required, MaxLength: f.MaxLength,
                    Options: f.Options?.Select(o => new FieldOption(o.Value, o.Label)).ToList(),
                    Editable: zapis && !f.ReadOnly, HasDefault: !f.Required),
                translator))
            .ToList();
        var (zastosowane, uklad) = await uklady.ZastosujFormularzAsync(e.ZasobUkladu, pola, cancellationToken).ConfigureAwait(false);
        return new FormularzDodatkuMetadane(EkranyMapper.Dto(e, translator, uprawnienia), zastosowane, uklad);
    }
}

/// <summary>Metadane listy ekranu dodatku (kształt jak <c>metadane-listy</c> rdzenia, więc działa z <c>mkp-dynamic-list</c>).</summary>
[RequiresPermission("dodatki.odczyt")]
public sealed record MetadaneListyDodatku(string Dodatek, string Ekran) : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneListyDodatkuHandler(DodatkiRejestr rejestr, ICurrentPermissions permissions, ITranslator translator, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyDodatku, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyDodatku request, CancellationToken cancellationToken)
    {
        var dostep = await EkranyMapper.DostepnyAsync(rejestr, permissions, request.Dodatek, request.Ekran, AddonScreenKinds.List, cancellationToken).ConfigureAwait(false);
        if (dostep.IsFailure)
        {
            return dostep.Error;
        }

        var e = dostep.Value.Ekran;
        var kolumny = e.Ekran.Fields
            .Select(f => new ColumnMetadata(f.Name, f.Label, f.Type, f.Order, f.Sortable, f.Sortable ? f.Name : null))
            .OrderBy(c => c.Order).ThenBy(c => c.Name, StringComparer.Ordinal)
            .ToList();
        var lista = MetadataLocalizer.Localize(new ListMetadata(kolumny, [], [.. kolumny.Where(c => c.Sortable).Select(c => c.Name)]), translator);
        return await uklady.ZastosujListeAsync(e.ZasobUkladu, lista, cancellationToken).ConfigureAwait(false);
    }
}
