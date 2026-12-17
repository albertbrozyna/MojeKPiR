using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.SrodkiTrwale;

/// <summary>Adopcja pól własnych przez kartę środka trwałego (wzorzec: docs/CUSTOM-FIELDS.md). Mapowanie JSONB: <c>SrodekTrwalyConfiguration</c> w Infrastructure.</summary>
internal static class SrodekTrwalyPolaWlasne
{
    public const string EntityType = SrodkiTrwaleSupport.TypZasobu;
}

internal sealed class SrodekTrwalyCustomFieldsHost : ICustomFieldsHost
{
    public string EntityType => SrodekTrwalyPolaWlasne.EntityType;

    public string DisplayName => "Środek trwały";

    public Type EntityClrType => typeof(SrodekTrwaly);

    public string WritePermission => "srodki-trwale.edycja";
}

/// <summary>Środek trwały jako cel referencji z innych pól własnych (istnienie w bieżącym tenancie — filtr EF + RLS).</summary>
internal sealed class SrodekTrwalyReferenceTarget(ISrodekTrwalyRepository srodki) : ICustomFieldReferenceTarget
{
    public string EntityType => SrodekTrwalyPolaWlasne.EntityType;

    public async Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        await srodki.GetAsync(new SrodekTrwalyId(id), cancellationToken).ConfigureAwait(false) is not null;
}

internal sealed class SrodekTrwalyCustomFieldsFormMetadata(ICustomFieldsService service, CustomFieldRegistry registry) : IFieldMetadataProvider<DaneSrodkaTrwalegoDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DaneSrodkaTrwalegoDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return CustomFieldsMetadata.Fields(registry.Host(SrodekTrwalyPolaWlasne.EntityType)!, service, registry, context.Permissions, true);
    }
}

internal sealed class SrodekTrwalyCustomFieldsListMetadata(ICustomFieldsService service, CustomFieldRegistry registry) : IListMetadataProvider<SrodekTrwalyPodsumowanieDto>
{
    public ListMetadata Get(ActionContext permissions) => CustomFieldsMetadata.List(registry.Host(SrodekTrwalyPolaWlasne.EntityType)!, service, registry);
}
