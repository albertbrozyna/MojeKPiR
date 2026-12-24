using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Abstractions.Metadata;

/// <summary>Typ pola formularza (kontrakt UI, ADR-044); nowy typ = nowa wartość i renderer w SPA.</summary>
public static class FieldTypes
{
    public const string Text = "text";
    public const string Nip = "nip";
    public const string Iban = "iban";
    public const string Money = "money";

    /// <summary>Liczba dziesiętna (właściwość <c>decimal</c>): w JSON zawsze tekst, jak kwoty.</summary>
    public const string DecimalNumber = "decimal";

    /// <summary>Liczba całkowita (właściwość <c>int</c>): w JSON liczba.</summary>
    public const string WholeNumber = "integer";
    public const string Date = "date";
    public const string Enum = "enum";
    public const string Lookup = "lookup";
    public const string Boolean = "boolean";
    public const string Textarea = "textarea";

    /// <summary>Wartość tajna: wpisywana w polu hasła, nigdy niezwracana przez API.</summary>
    public const string Haslo = "password";

    /// <summary>Mały plik przesyłany w formularzu jako Base64 (np. certyfikat), nigdy niezwracany przez API.</summary>
    public const string Plik = "file";
}

public sealed record FieldOption(string Value, string Label);

/// <summary>Deklaratywny warunek: <c>pole operator wartość</c> (operatory: <c>eq</c>, <c>ne</c>, <c>in</c>, <c>notEmpty</c>).</summary>
public sealed record FieldCondition(string Field, string Operator, IReadOnlyList<string>? Values = null);

/// <summary>
/// Metadane pola formularza. Walidacja po stronie klienta jest wyłącznie UX — źródłem prawdy pozostaje backend (walidatory).
/// </summary>
public sealed record FieldMetadata(
    string Name,
    string Type,
    string Label,
    int Order,
    string? Section = null,
    bool Required = false,
    int? MinLength = null,
    int? MaxLength = null,
    decimal? Min = null,
    decimal? Max = null,
    string? Pattern = null,
    IReadOnlyList<FieldOption>? Options = null,
    string? LookupSource = null,
    bool Visible = true,
    bool Editable = true,
    FieldCondition? VisibleWhen = null,
    FieldCondition? RequiredWhen = null,
    bool HasDefault = false);

/// <summary>Kontekst budowania metadanych formularza: stan zasobu (<c>null</c> dla nowego) i uprawnienia użytkownika.</summary>
public sealed record FormMetadataContext<TResource>(TResource? Resource, ActionContext Permissions)
    where TResource : class;

/// <summary>Dostawca pól formularza zasobu; wielu dostawców na zasób (moduł może dołożyć pole bez edycji cudzego kodu).</summary>
public interface IFieldMetadataProvider<TResource>
    where TResource : class
{
    IEnumerable<FieldMetadata> GetFields(FormMetadataContext<TResource> context);
}

/// <summary>
/// Kolumna listy. <c>SortKey</c> to klucz sortowania z whitelisty zapytania (np. <c>utworzono</c> dla kolumny <c>utworzonoO</c>); wymagany, gdy kolumna jest sortowalna.
/// <c>Options</c> — etykiety wartości (np. enum statusu); SPA wyświetla etykietę zamiast surowej wartości.
/// </summary>
public sealed record ColumnMetadata(
    string Name, string Label, string Type, int Order, bool Sortable = false, string? SortKey = null, string? Format = null,
    IReadOnlyList<FieldOption>? Options = null);

public sealed record FilterMetadata(string Name, string Label, string Type, IReadOnlyList<FieldOption>? Options = null);

public sealed record ListMetadata(
    IReadOnlyList<ColumnMetadata> Columns, IReadOnlyList<FilterMetadata> Filters, IReadOnlyList<string> Sorts, UkladyUI.UkladZastosowanyDto? Uklad = null);

/// <summary>Dostawca metadanych listy zasobu (kolumny, filtry, dozwolone sortowania — z tej samej whitelisty co zapytanie).</summary>
public interface IListMetadataProvider<TResource>
    where TResource : class
{
    ListMetadata Get(ActionContext permissions);
}

/// <summary>Agreguje dostawców metadanych zasobu. Zduplikowana nazwa pola/kolumny/filtra to błąd (konflikt modułów), nie ciche nadpisanie.</summary>
public sealed class FormMetadataCatalog(IServiceProvider services)
{
    public IReadOnlyList<FieldMetadata> Fields<TResource>(FormMetadataContext<TResource> context)
        where TResource : class
    {
        ArgumentNullException.ThrowIfNull(context);
        var fields = ((IEnumerable<IFieldMetadataProvider<TResource>>?)services.GetService(typeof(IEnumerable<IFieldMetadataProvider<TResource>>)) ?? [])
            .SelectMany(p => p.GetFields(context))
            .OrderBy(f => f.Order).ThenBy(f => f.Name, StringComparer.Ordinal)
            .ToList();
        EnsureUnique(fields.Select(f => f.Name), "pola", typeof(TResource));
        return Translator is { } t ? fields.Select(f => MetadataLocalizer.Localize(f, t)).ToList() : fields;
    }

    public ListMetadata List<TResource>(ActionContext permissions)
        where TResource : class
    {
        var parts = ((IEnumerable<IListMetadataProvider<TResource>>?)services.GetService(typeof(IEnumerable<IListMetadataProvider<TResource>>)) ?? [])
            .Select(p => p.Get(permissions))
            .ToList();
        var columns = parts.SelectMany(p => p.Columns).OrderBy(c => c.Order).ThenBy(c => c.Name, StringComparer.Ordinal).ToList();
        var filters = parts.SelectMany(p => p.Filters).ToList();
        var sorts = parts.SelectMany(p => p.Sorts).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        EnsureUnique(columns.Select(c => c.Name), "kolumny", typeof(TResource));
        EnsureUnique(filters.Select(f => f.Name), "filtry", typeof(TResource));
        return Translator is { } t ? MetadataLocalizer.Localize(new ListMetadata(columns, filters, sorts), t) : new ListMetadata(columns, filters, sorts);
    }

    /// <summary>Tłumacz bieżącego żądania (ADR-064); etykiety w metadanych mogą być kluczem, słownikiem języków (JSON) albo zwykłym tekstem.</summary>
    private ITranslator? Translator => (ITranslator?)services.GetService(typeof(ITranslator));

    private static void EnsureUnique(IEnumerable<string> names, string what, Type resource)
    {
        var duplicate = names.GroupBy(n => n, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Duplikat {what} '{duplicate.Key}' w metadanych zasobu {resource.Name}.");
        }
    }
}
