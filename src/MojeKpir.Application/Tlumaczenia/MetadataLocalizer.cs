using MojeKpir.Application.Abstractions.Metadata;

namespace MojeKpir.Application.Tlumaczenia;

/// <summary>
/// Lokalizuje etykiety metadanych UI (ADR-064): <c>Label</c>/<c>Section</c>/opcje/kolumny/filtry mogą być kluczem tłumaczenia,
/// słownikiem <c>{"pl":"…","en":"…"}</c> (np. etykieta pola własnego) lub zwykłym tekstem (bez zmian). Kształt odpowiedzi się nie zmienia.
/// </summary>
public static class MetadataLocalizer
{
    public static FieldMetadata Localize(FieldMetadata field, ITranslator translator)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(translator);
        return field with
        {
            Label = translator.Label(field.Label),
            Section = field.Section is null ? null : translator.Label(field.Section),
            Options = Options(field.Options, translator),
        };
    }

    public static ListMetadata Localize(ListMetadata list, ITranslator translator)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(translator);
        return list with
        {
            Columns = list.Columns.Select(c => c with { Label = translator.Label(c.Label), Options = Options(c.Options, translator) }).ToList(),
            Filters = list.Filters.Select(f => f with { Label = translator.Label(f.Label), Options = Options(f.Options, translator) }).ToList(),
        };
    }

    private static List<FieldOption>? Options(IReadOnlyList<FieldOption>? options, ITranslator translator) =>
        options?.Select(o => o with { Label = translator.Label(o.Label) }).ToList();
}
