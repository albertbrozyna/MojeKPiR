using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Metadata;

namespace MojeKpir.Application.PolaWlasne;

/// <summary>
/// Buduje metadane UI (ADR-044) z aktywnych definicji pól własnych tenanta. Dostawcy encji (po jednym pliku na encję) wołają te metody;
/// definicje muszą być wcześniej załadowane (<see cref="ICustomFieldsService.PreloadAsync"/> w handlerze metadanych).
/// </summary>
public static class CustomFieldsMetadata
{
    public const int OrderBase = 1000;

    public static IEnumerable<FieldMetadata> Fields(ICustomFieldsHost host, ICustomFieldsService service, CustomFieldRegistry registry, ActionContext permissions, bool resourceEditable)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(permissions);
        var editable = resourceEditable && permissions.Has(host.WritePermission);
        foreach (var definition in service.Loaded(host.EntityType))
        {
            if (registry.Type(definition.Typ) is not { } type)
            {
                continue;
            }

            var hints = type.UiHints(service.OptionsOf(definition));
            yield return new FieldMetadata(
                PolaWlasneSupport.FieldPrefix + definition.Klucz, hints.UiType, definition.Etykieta, OrderBase + definition.Kolejnosc, definition.Grupa ?? "ui.pola_wlasne.grupa_domyslna",
                definition.Wymagane, null, hints.MaxLength, hints.Min, hints.Max, hints.Pattern, hints.Options, hints.LookupSource, true, editable);
        }
    }

    public static ListMetadata List(ICustomFieldsHost host, ICustomFieldsService service, CustomFieldRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(registry);
        var columns = new List<ColumnMetadata>();
        var filters = new List<FilterMetadata>();
        var sorts = new List<string>();
        foreach (var definition in service.Loaded(host.EntityType).Where(d => !d.Wrazliwe))
        {
            if (registry.Type(definition.Typ) is not { } type)
            {
                continue;
            }

            var name = PolaWlasneSupport.FieldPrefix + definition.Klucz;
            var hints = type.UiHints(service.OptionsOf(definition));
            var sortable = definition.Przeszukiwalne && type.SortKind != FieldSortKind.None;
            columns.Add(new ColumnMetadata(name, definition.Etykieta, hints.UiType, OrderBase + definition.Kolejnosc, sortable, sortable ? name : null));
            if (sortable)
            {
                sorts.Add(name);
            }

            if (definition.Przeszukiwalne && type.FilterOperators.Count > 0)
            {
                filters.Add(new FilterMetadata(name, definition.Etykieta, hints.UiType, hints.Options));
            }
        }

        return new ListMetadata(columns, filters, sorts);
    }
}
