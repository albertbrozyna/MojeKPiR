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

/// <summary>Dokłada wbudowane akcje do typu zasobu opisanego przez inny moduł (np. akcja „załączniki” na kontrahencie).</summary>
public interface IActionResourceExtension
{
    string ResourceCode { get; }

    IReadOnlyList<ActionDescriptor> Actions { get; }
}

/// <summary>Rejestr typów zasobów akcji (kod i typ CLR muszą być unikalne).</summary>
public sealed class ActionResourceTypes
{
    private readonly List<ActionResourceType> _types;

    public ActionResourceTypes(IEnumerable<IActionResourceDescriptor> descriptors, IEnumerable<IActionResourceExtension>? extensions = null)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        _types = [.. descriptors.Select(d => d.Describe())];
        // Rozszerzenia dokładają akcje do istniejącego typu zasobu (OCP: moduł dokłada akcję bez edycji deskryptora innego modułu).
        foreach (var extension in extensions ?? [])
        {
            var index = _types.FindIndex(t => string.Equals(t.Code, extension.ResourceCode, StringComparison.Ordinal));
            if (index < 0)
            {
                throw new InvalidOperationException($"Rozszerzenie akcji wskazuje nieznany typ zasobu '{extension.ResourceCode}'.");
            }

            var existing = _types[index];
            var powtorzona = extension.Actions.FirstOrDefault(a => existing.Actions.Any(e => e.Code == a.Code));
            if (powtorzona is not null)
            {
                throw new InvalidOperationException($"Akcja '{powtorzona.Code}' typu zasobu '{existing.Code}' jest zdefiniowana więcej niż raz.");
            }

            _types[index] = existing with { Actions = [.. existing.Actions, .. extension.Actions] };
        }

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
