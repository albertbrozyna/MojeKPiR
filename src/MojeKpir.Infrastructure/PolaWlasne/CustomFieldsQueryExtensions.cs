using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MojeKpir.Application.PolaWlasne;

namespace MojeKpir.Infrastructure.PolaWlasne;

/// <summary>
/// Filtrowanie i sortowanie po polach własnych. Filtr to sparametryzowane zapytanie bazowe (<c>FromSqlRaw</c>): tekst SQL składa się
/// wyłącznie ze stałych fragmentów i numerów parametrów, a klucz pola i wartości trafiają jako parametry. Zawieranie JSONB (<c>@&gt;</c>)
/// korzysta z indeksu GIN.
/// </summary>
public static class CustomFieldsQueryExtensions
{
    public static IQueryable<T> WithCustomFieldFilters<T>(this DbSet<T> set, DbContext db, CustomFieldQuery? query)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(db);
        if (query is not { Filters.Count: > 0 })
        {
            return set;
        }

        var table = db.Model.FindEntityType(typeof(T))?.GetTableName() ?? throw new InvalidOperationException($"Brak tabeli dla {typeof(T).Name}.");
        var parameters = new List<object>();
        var predicates = new List<string>();
        foreach (var filter in query.Filters)
        {
            predicates.Add(Predicate(filter, parameters));
        }

        // Nazwa tabeli pochodzi z modelu EF (nie z danych użytkownika); wartości — wyłącznie parametry.
#pragma warning disable EF1002
        return set.FromSqlRaw($"SELECT *, xmin FROM {table} WHERE {string.Join(" AND ", predicates)}", [.. parameters]);
#pragma warning restore EF1002
    }

    public static IOrderedQueryable<T> OrderByCustomField<T>(this IQueryable<T> query, CustomFieldSort sort, bool descending)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(sort);
        var key = sort.Key;
        return (sort.Kind, descending) switch
        {
            (FieldSortKind.Number, false) => query.OrderBy(e => CustomFieldsSql.Number(EF.Property<CustomFieldValues>(e, CustomFieldsModel.PropertyName), key)),
            (FieldSortKind.Number, true) => query.OrderByDescending(e => CustomFieldsSql.Number(EF.Property<CustomFieldValues>(e, CustomFieldsModel.PropertyName), key)),
            (FieldSortKind.MoneyAmount, false) => query.OrderBy(e => CustomFieldsSql.MoneyAmount(EF.Property<CustomFieldValues>(e, CustomFieldsModel.PropertyName), key)),
            (FieldSortKind.MoneyAmount, true) => query.OrderByDescending(e => CustomFieldsSql.MoneyAmount(EF.Property<CustomFieldValues>(e, CustomFieldsModel.PropertyName), key)),
            (_, false) => query.OrderBy(e => CustomFieldsSql.Text(EF.Property<CustomFieldValues>(e, CustomFieldsModel.PropertyName), key)),
            _ => query.OrderByDescending(e => CustomFieldsSql.Text(EF.Property<CustomFieldValues>(e, CustomFieldsModel.PropertyName), key)),
        };
    }

    private static string Predicate(CustomFieldFilter filter, List<object> parameters)
    {
        var plan = filter.Plan;
        string P(object value)
        {
            parameters.Add(value);
            return "{" + (parameters.Count - 1).ToString(CultureInfo.InvariantCulture) + "}";
        }

        switch (plan.Kind)
        {
            case FieldFilterKind.JsonContains:
                var document = FieldNode.Map([new FieldProperty(filter.Key, plan.ContainsValue!)]);
                return $"pola_wlasne @> {P(document.ToJson())}::jsonb";
            case FieldFilterKind.TextContains:
                return $"pola_wlasne_tekst(pola_wlasne, {P(filter.Key)}) ILIKE {P("%" + Escape(plan.Text!) + "%")} ESCAPE '\\'";
            case FieldFilterKind.TextGreater:
                return $"pola_wlasne_tekst(pola_wlasne, {P(filter.Key)}) COLLATE \"C\" > {P(plan.Text!)} COLLATE \"C\"";
            case FieldFilterKind.TextLess:
                return $"pola_wlasne_tekst(pola_wlasne, {P(filter.Key)}) COLLATE \"C\" < {P(plan.Text!)} COLLATE \"C\"";
            case FieldFilterKind.NumberGreater:
            case FieldFilterKind.NumberLess:
                var function = plan.SubKey == "kwota" ? "pola_wlasne_kwota" : "pola_wlasne_liczba";
                var op = plan.Kind == FieldFilterKind.NumberGreater ? ">" : "<";
                return $"{function}(pola_wlasne, {P(filter.Key)}) {op} {P(plan.Number!.Value)}";
            default:
                throw new InvalidOperationException($"Nieobsługiwany rodzaj filtra {plan.Kind}.");
        }
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
