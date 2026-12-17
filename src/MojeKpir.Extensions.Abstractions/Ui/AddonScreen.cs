using System.Text.RegularExpressions;

namespace MojeKpir.Extensions.Ui;

/// <summary>Rodzaje ekranów dodatku renderowanych przez SPA bez kompilacji (ADR-069).</summary>
public static class AddonScreenKinds
{
    /// <summary>Lista: <c>GET {DataEndpoint}</c> zwraca <c>{ items, nextCursor }</c>.</summary>
    public const string List = "lista";

    /// <summary>Formularz: <c>GET/PUT/DELETE {DataEndpoint}/{id}</c>, <c>POST {DataEndpoint}</c> (odpowiedź z <c>id</c>).</summary>
    public const string Form = "formularz";
}

/// <summary>Typy pól ekranu dodatku — te same co w metadanych UI rdzenia (ADR-044).</summary>
public static class AddonFieldTypes
{
    public const string Text = "text";
    public const string Textarea = "textarea";
    public const string DecimalNumber = "decimal";
    public const string Money = "money";
    public const string Date = "date";
    public const string Boolean = "boolean";
    public const string Enum = "enum";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Text, Textarea, DecimalNumber, Money, Date, Boolean, Enum };
}

/// <summary>Opcja pola wyboru; <see cref="Label"/> może być kluczem tłumaczenia z katalogu dodatku.</summary>
public sealed record AddonFieldOption(string Value, string Label);

/// <summary>
/// Pole formularza albo kolumna listy ekranu dodatku. <see cref="Label"/> to klucz tłumaczenia z katalogu dodatku (zalecane), słownik języków (JSON)
/// albo zwykły tekst. Walidacja po stronie klienta to wyłącznie UX — źródłem prawdy są walidatory endpointu dodatku.
/// </summary>
public sealed record AddonField(
    string Name,
    string Type,
    string Label,
    int Order,
    bool Required = false,
    int? MaxLength = null,
    IReadOnlyList<AddonFieldOption>? Options = null,
    string? Section = null,
    bool Sortable = false,
    bool ReadOnly = false);

/// <summary>Pozycja menu ekranu (grupa i kolejność jak w <c>INavigationProvider</c> rdzenia).</summary>
public sealed record AddonMenuItem(string Group, int Order, string? Icon = null);

/// <summary>
/// Ekran dodatku zadeklarowany danymi (kontrakt 1.1, ADR-069). Rdzeń wystawia go w rejestrze <c>GET /api/v1/dodatki/ekrany</c> (filtr uprawnień),
/// tworzy zasób układu <c>dodatek.{dodatek}.{ekran}</c> (edytor „Dostosuj widok” działa automatycznie) i — gdy podano <see cref="Menu"/> —
/// pozycję menu prowadzącą do <c>/dodatki/{dodatek}/{ekran}</c>. Dane czyta i zapisuje SPA przez endpointy dodatku (<see cref="DataEndpoint"/>),
/// które jak każdy endpoint podlegają authz, izolacji tenantów i audytowi.
/// </summary>
/// <param name="Id">Identyfikator ekranu w obrębie dodatku (<c>^[a-z0-9][a-z0-9-]{0,31}$</c>).</param>
/// <param name="Kind"><see cref="AddonScreenKinds"/>.</param>
/// <param name="Title">Tytuł (klucz tłumaczenia albo tekst).</param>
/// <param name="Permission">Uprawnienie wymagane do zobaczenia ekranu (musi istnieć w katalogu uprawnień — zwykle zadeklarowane przez dodatek).</param>
/// <param name="DataEndpoint">Ścieżka endpointu dodatku względem <c>/api/v1/</c>, np. <c>notatki</c>.</param>
/// <param name="Fields">Pola formularza (<see cref="AddonScreenKinds.Form"/>) albo kolumny listy (<see cref="AddonScreenKinds.List"/>).</param>
/// <param name="WritePermission">Uprawnienie zapisu (formularz); bez niego formularz jest tylko do odczytu. <c>null</c> = jak <paramref name="Permission"/>.</param>
/// <param name="FormScreen">Lista: identyfikator ekranu-formularza otwieranego dla wiersza i przycisku „Nowy”.</param>
/// <param name="ListScreen">Formularz: identyfikator ekranu-listy (powrót po zapisie/usunięciu).</param>
/// <param name="Menu">Pozycja menu; <c>null</c> = ekran bez pozycji menu (np. formularz).</param>
public sealed partial record AddonScreen(
    string Id,
    string Kind,
    string Title,
    string Permission,
    string DataEndpoint,
    IReadOnlyList<AddonField> Fields,
    string? WritePermission = null,
    string? FormScreen = null,
    string? ListScreen = null,
    AddonMenuItem? Menu = null)
{
    public const int MaxFields = 60;

    /// <summary>Opis pierwszego błędu deklaracji albo <c>null</c>, gdy ekran jest poprawny strukturalnie.</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Id) || !IdRegex().IsMatch(Id))
        {
            return "id ekranu musi pasować do ^[a-z0-9][a-z0-9-]{0,31}$";
        }

        if (Kind is not (AddonScreenKinds.List or AddonScreenKinds.Form))
        {
            return $"ekran {Id}: rodzaj musi być '{AddonScreenKinds.List}' albo '{AddonScreenKinds.Form}'";
        }

        if (string.IsNullOrWhiteSpace(Title) || string.IsNullOrWhiteSpace(Permission))
        {
            return $"ekran {Id}: tytuł i uprawnienie są wymagane";
        }

        if (string.IsNullOrWhiteSpace(DataEndpoint) || !EndpointRegex().IsMatch(DataEndpoint) || DataEndpoint.Contains("..", StringComparison.Ordinal) || DataEndpoint.Contains("//", StringComparison.Ordinal))
        {
            return $"ekran {Id}: dataEndpoint musi być ścieżką względną (małe litery, cyfry, / _ -), np. 'notatki'";
        }

        if (Fields is null || Fields.Count == 0 || Fields.Count > MaxFields)
        {
            return $"ekran {Id}: od 1 do {MaxFields} pól";
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in Fields)
        {
            if (field is null || string.IsNullOrWhiteSpace(field.Name) || !FieldRegex().IsMatch(field.Name) || !names.Add(field.Name))
            {
                return $"ekran {Id}: nazwy pól unikalne, ^[a-zA-Z][a-zA-Z0-9]{{0,63}}$";
            }

            if (!AddonFieldTypes.All.Contains(field.Type) || string.IsNullOrWhiteSpace(field.Label))
            {
                return $"ekran {Id}: pole {field.Name} ma nieznany typ albo pustą etykietę";
            }

            if (field.Type == AddonFieldTypes.Enum && (field.Options is null || field.Options.Count == 0))
            {
                return $"ekran {Id}: pole wyboru {field.Name} wymaga opcji";
            }
        }

        return (Kind == AddonScreenKinds.List && ListScreen is not null) || (Kind == AddonScreenKinds.Form && FormScreen is not null)
            ? $"ekran {Id}: lista wskazuje formScreen, formularz wskazuje listScreen"
            : null;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,31}$")]
    private static partial Regex IdRegex();

    [GeneratedRegex("^[a-z0-9][a-z0-9/_-]{0,127}$")]
    private static partial Regex EndpointRegex();

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9]{0,63}$")]
    private static partial Regex FieldRegex();
}

/// <summary>
/// Punkt rozszerzeń: dodatek deklaruje swoje ekrany. Implementacja musi mieć publiczny konstruktor bezparametrowy — rdzeń czyta deklaracje
/// przy starcie (jak <c>IPermissionProvider</c>), bez dostępu do DI. Nowy ekran = nowa pozycja, bez edycji SPA ani rdzenia.
/// </summary>
public interface IAddonScreenProvider
{
    IEnumerable<AddonScreen> Screens { get; }
}
