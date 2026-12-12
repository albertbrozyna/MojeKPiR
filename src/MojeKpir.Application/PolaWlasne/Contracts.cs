using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne;

/// <summary>Sposób sortowania po wartości pola własnego (mapowany przez infrastrukturę na stałe wyrażenia SQL).</summary>
public enum FieldSortKind
{
    None = 0,
    Text = 1,
    Number = 2,
    MoneyAmount = 3,
}

/// <summary>Rodzaj predykatu filtra po polu własnym. Infrastruktura mapuje je na stałe, sparametryzowane fragmenty SQL (bez sklejania tekstu).</summary>
public enum FieldFilterKind
{
    /// <summary>Zawieranie JSONB (<c>@&gt;</c>) — korzysta z indeksu GIN.</summary>
    JsonContains = 0,
    TextContains = 1,
    TextGreater = 2,
    TextLess = 3,
    NumberGreater = 4,
    NumberLess = 5,
}

/// <summary>Plan filtra: rodzaj + znormalizowana wartość (<see cref="ContainsValue"/> w formie zapisu, <see cref="SubKey"/> dla pól złożonych, np. kwota).</summary>
public sealed record FieldFilterPlan(FieldFilterKind Kind, string? Text = null, decimal? Number = null, FieldNode? ContainsValue = null, string? SubKey = null);

/// <summary>Podpowiedzi UI dla typu pola (mapowane na <see cref="FieldMetadata"/>).</summary>
public sealed record FieldUiHints(
    string UiType, int? MaxLength = null, decimal? Min = null, decimal? Max = null, string? Pattern = null,
    IReadOnlyList<FieldOption>? Options = null, string? LookupSource = null);

/// <summary>Weryfikacja istnienia referencji (typ <c>reference</c>) — zawsze w kontekście bieżącego tenanta.</summary>
public interface IReferenceResolver
{
    bool IsKnownEntity(string entityType);

    Task<bool> ExistsAsync(string entityType, Guid id, CancellationToken cancellationToken);
}

/// <summary>Kontekst walidacji wartości pola: klucz, opcje definicji (JSON lub <c>null</c>) i resolver referencji.</summary>
public sealed record FieldContext(string Key, FieldNode? Options, IReferenceResolver References);

/// <summary>
/// Typ pola własnego. Nowy typ = nowa klasa w dowolnym assembly modułu/pluginu (wykrywana skanem, bez edycji rdzenia).
/// Wartość jest zapisywana w kolumnie JSONB w postaci znormalizowanej (<see cref="NormalizeAsync"/>).
/// </summary>
public interface IFieldType
{
    /// <summary>Stabilny klucz typu (np. <c>text</c>); część kontraktu API i danych.</summary>
    string Key { get; }

    string DisplayName { get; }

    /// <summary>Operatory filtra dozwolone dla typu (<c>eq</c>, <c>contains</c>, <c>gt</c>, <c>lt</c>); pierwszy jest domyślnym.</summary>
    IReadOnlyList<string> FilterOperators { get; }

    FieldSortKind SortKind { get; }

    /// <summary>JSON Schema opcji definicji (np. maxLength, wartości słownika).</summary>
    string OptionsSchemaJson { get; }

    /// <summary>JSON Schema zapisanej wartości (zależny od opcji, np. enum dla wyboru).</summary>
    string ValueSchemaJson(FieldNode? options);

    Result ValidateOptions(FieldNode? options, IReferenceResolver references);

    /// <summary>Waliduje i normalizuje wartość wejściową; zwraca formę zapisu (JSON). Nie dostaje <c>null</c> — to obsługuje serwis.</summary>
    ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken);

    Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context);

    FieldUiHints UiHints(FieldNode? options);
}

/// <summary>Cel referencji typu <c>reference</c>: encja, której identyfikator można wskazać w polu własnym (istnienie sprawdzane w tenancie).</summary>
public interface ICustomFieldReferenceTarget
{
    string EntityType { get; }

    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>
/// Opt-in encji do pól własnych (jeden plik na encję): klucz typu encji, typ CLR (dla mapowania JSONB w infrastrukturze) i uprawnienie
/// zapisu, od którego zależy edytowalność pól w metadanych UI. Mapowanie kolumny: <c>builder.HasCustomFields()</c> w konfiguracji EF encji.
/// </summary>
public interface ICustomFieldsHost
{
    string EntityType { get; }

    string DisplayName { get; }

    Type EntityClrType { get; }

    string WritePermission { get; }
}

/// <summary>Dostęp do kolumny JSONB encji (implementacja w infrastrukturze, przez śledzoną encję EF).</summary>
public interface ICustomFieldsAccessor
{
    CustomFieldValues Get(object entity);

    void Set(object entity, CustomFieldValues values);
}
