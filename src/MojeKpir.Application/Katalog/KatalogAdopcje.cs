using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Katalog;

namespace MojeKpir.Application.Katalog;

/// <summary>Adopcja pól własnych przez pozycję katalogu (wzorzec: docs/CUSTOM-FIELDS.md). Mapowanie kolumny JSONB: <c>KatalogCustomFieldsConfiguration</c> w Infrastructure.</summary>
internal static class KatalogPolaWlasne
{
    public const string EntityType = KatalogSupport.TypZasobu;
}

internal sealed class KatalogCustomFieldsHost : ICustomFieldsHost
{
    public string EntityType => KatalogPolaWlasne.EntityType;

    public string DisplayName => "Pozycja katalogu";

    public Type EntityClrType => typeof(PozycjaKatalogu);

    public string WritePermission => "katalog.edycja";
}

/// <summary>Pozycja katalogu jako cel referencji z innych pól własnych (istnienie w bieżącym tenancie — filtr EF + RLS).</summary>
internal sealed class PozycjaKataloguReferenceTarget(IPozycjaKatalogRepository pozycje) : ICustomFieldReferenceTarget
{
    public string EntityType => KatalogPolaWlasne.EntityType;

    public async Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        await pozycje.GetAsync(new PozycjaKataloguId(id), cancellationToken).ConfigureAwait(false) is not null;
}

internal sealed class KatalogCustomFieldsFormMetadata(ICustomFieldsService service, CustomFieldRegistry registry) : IFieldMetadataProvider<PozycjaKataloguDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PozycjaKataloguDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return CustomFieldsMetadata.Fields(registry.Host(KatalogPolaWlasne.EntityType)!, service, registry, context.Permissions, context.Resource is not { Zarchiwizowana: true });
    }
}

internal sealed class KatalogCustomFieldsListMetadata(ICustomFieldsService service, CustomFieldRegistry registry) : IListMetadataProvider<PozycjaKataloguDto>
{
    public ListMetadata Get(ActionContext permissions) => CustomFieldsMetadata.List(registry.Host(KatalogPolaWlasne.EntityType)!, service, registry);
}

/// <summary>Właściciel załączników „pozycja-katalogu” (zdjęcie produktu, karta katalogowa); wzorzec jak kontrahent (ADR-049).</summary>
internal sealed class PozycjaKataloguWlascicielZalacznikow(IPozycjaKatalogRepository pozycje) : IWlascicielZalacznika
{
    public string Typ => KatalogSupport.TypZasobu;

    public string Nazwa => "Pozycja katalogu";

    public string UprawnienieOdczytu => "katalog.odczyt";

    public string UprawnienieZapisu => "katalog.edycja";

    public IReadOnlySet<string> DozwoloneTypyTresci { get; } = new HashSet<string>(
        [MagicBytesDetector.Pdf, MagicBytesDetector.Jpeg, MagicBytesDetector.Png, MagicBytesDetector.Text], StringComparer.Ordinal);

    public async Task<bool> IstniejeAsync(Guid id, CancellationToken cancellationToken) =>
        await pozycje.GetAsync(new PozycjaKataloguId(id), cancellationToken).ConfigureAwait(false) is not null;

    public async Task<string?> EtykietaAsync(Guid id, CancellationToken cancellationToken) =>
        (await pozycje.GetAsync(new PozycjaKataloguId(id), cancellationToken).ConfigureAwait(false))?.Nazwa;

    public string? SciezkaUi(Guid id) => $"/katalog/{id}";
}

/// <summary>Akcje na karcie pozycji: lista załączników i dodanie pliku (przyciski z rejestru akcji, konfigurowalne wg ADR-047).</summary>
internal sealed class PozycjaKataloguZalacznikiActionProvider : IActionProvider<PozycjaKataloguDto>
{
    public const string Lista = "zalaczniki";
    public const string Dodaj = "dodaj-zalacznik";

    public IEnumerable<ActionDefinition> GetActions(PozycjaKataloguDto p)
    {
        ArgumentNullException.ThrowIfNull(p);
        yield return new ActionDefinition(
            new ResourceAction(Lista, "Załączniki", "GET", $"/api/v1/zalaczniki?wlascicielTyp={KatalogSupport.TypZasobu}&wlascicielId={p.Id}"), "zalaczniki.odczyt");
        yield return new ActionDefinition(
            new ResourceAction(Dodaj, "Dodaj załącznik", "POST", "/api/v1/zalaczniki"), "zalaczniki.dodaj", p.Zarchiwizowana ? "Pozycja jest zarchiwizowana." : null);
    }
}

/// <summary>Dokłada akcje załączników do katalogu typu zasobu „pozycja-katalogu” (bez edycji deskryptora modułu).</summary>
internal sealed class PozycjaKataloguZalacznikiActionExtension : IActionResourceExtension
{
    public string ResourceCode => KatalogSupport.TypZasobu;

    public IReadOnlyList<ActionDescriptor> Actions { get; } =
    [
        new(PozycjaKataloguZalacznikiActionProvider.Lista, "Załączniki", "zalaczniki.odczyt"),
        new(PozycjaKataloguZalacznikiActionProvider.Dodaj, "Dodaj załącznik", "zalaczniki.dodaj"),
    ];
}
