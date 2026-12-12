namespace MojeKpir.Application.Abstractions.Actions;

/// <summary>Opis akcji znanej systemowi (dla katalogu akcji i panelu dostosowań); statyczny, bez instancji zasobu.</summary>
public sealed record ActionDescriptor(string Code, string DefaultLabel, string? RequiredPermission);

/// <summary>
/// Typ zasobu, na którym działają akcje: kod stabilny (klucz dostosowań), typ CLR zasobu w odpowiedziach <c>_actions</c>,
/// funkcja wyznaczająca identyfikator oraz lista wbudowanych akcji. Nowy zasób = nowa klasa implementująca <see cref="IActionResourceDescriptor"/>.
/// </summary>
public sealed record ActionResourceType(string Code, string DisplayName, Type ClrType, Func<object, string?> IdOf, IReadOnlyList<ActionDescriptor> Actions);

/// <summary>Deskryptor typu zasobu rejestrowany przez moduł (także plugin).</summary>
public interface IActionResourceDescriptor
{
    ActionResourceType Describe();
}

/// <summary>Rejestr typów zasobów akcji (kod i typ CLR muszą być unikalne).</summary>
public sealed class ActionResourceTypes
{
    private readonly List<ActionResourceType> _types;

    public ActionResourceTypes(IEnumerable<IActionResourceDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        _types = [.. descriptors.Select(d => d.Describe())];
        var duplicate = _types.GroupBy(t => t.Code, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Typ zasobu akcji '{duplicate.Key}' jest zarejestrowany więcej niż raz.");
        }
    }

    public IReadOnlyList<ActionResourceType> All => _types;

    public ActionResourceType? Find(Type clrType) => _types.FirstOrDefault(t => t.ClrType == clrType);

    public ActionResourceType? Find(string code) => _types.FirstOrDefault(t => string.Equals(t.Code, code, StringComparison.Ordinal));
}

/// <summary>Źródło dodatkowych definicji akcji dla zasobu (np. akcje własne firmy z konfiguracji); wynik przechodzi ten sam filtr uprawnień i stanu.</summary>
public interface IActionDefinitionSource
{
    Task<IReadOnlyList<ActionDefinition>> GetAsync(ActionResourceType type, object resource, CancellationToken cancellationToken);
}

/// <summary>
/// Dostosowanie prezentacji akcji po filtrze uprawnień i stanu. Implementacja może ukrywać i zmieniać wygląd/kolejność,
/// ale nie wolno jej zmieniać <c>Enabled</c>, <c>Method</c> ani <c>Href</c> (nie nadaje uprawnień).
/// </summary>
public interface IActionCustomizer
{
    Task<IReadOnlyList<ResourceAction>> CustomizeAsync(string resourceType, IReadOnlyList<ResourceAction> actions, CancellationToken cancellationToken);
}
