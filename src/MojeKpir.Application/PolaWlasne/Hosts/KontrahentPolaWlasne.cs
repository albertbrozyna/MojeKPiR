using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Domain.Kontrahenci;

namespace MojeKpir.Application.PolaWlasne.Hosts;

/// <summary>
/// Opt-in kontrahenta do pól własnych (wzorzec dla kolejnych encji — zob. docs/CUSTOM-FIELDS.md): klucz encji, cel referencji
/// i dostawcy metadanych UI. Mapowanie kolumny JSONB: <c>KontrahentCustomFieldsConfiguration</c> w Infrastructure.
/// </summary>
internal static class KontrahentPolaWlasne
{
    public const string EntityType = "kontrahent";
}

internal sealed class KontrahentCustomFieldsHost : ICustomFieldsHost
{
    public string EntityType => KontrahentPolaWlasne.EntityType;

    public string DisplayName => "Kontrahent";

    public Type EntityClrType => typeof(Kontrahent);

    public string WritePermission => "kontrahenci.edycja";
}

/// <summary>Kontrahent jako cel referencji z innych pól własnych (istnienie w bieżącym tenancie — filtr EF + RLS).</summary>
internal sealed class KontrahentReferenceTarget(IKontrahentRepository kontrahenci) : ICustomFieldReferenceTarget
{
    public string EntityType => KontrahentPolaWlasne.EntityType;

    public async Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        await kontrahenci.GetAsync(new KontrahentId(id), cancellationToken).ConfigureAwait(false) is not null;
}

internal sealed class KontrahentCustomFieldsFormMetadata(ICustomFieldsService service, CustomFieldRegistry registry)
    : IFieldMetadataProvider<KontrahentDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<KontrahentDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return CustomFieldsMetadata.Fields(registry.Host(KontrahentPolaWlasne.EntityType)!, service, registry, context.Permissions, context.Resource is not { Zarchiwizowany: true });
    }
}

internal sealed class KontrahentCustomFieldsListMetadata(ICustomFieldsService service, CustomFieldRegistry registry)
    : IListMetadataProvider<KontrahentDto>
{
    public ListMetadata Get(ActionContext permissions) => CustomFieldsMetadata.List(registry.Host(KontrahentPolaWlasne.EntityType)!, service, registry);
}
