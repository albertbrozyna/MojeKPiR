using Microsoft.Extensions.DependencyInjection;

namespace MojeKpir.Application.Abstractions.Actions;

public interface IActionCatalog
{
    /// <summary>Akcje bez dostosowań (tylko dostawcy wbudowani, filtr uprawnień i stanu).</summary>
    IReadOnlyList<ResourceAction> For<TResource>(TResource resource, ActionContext context);

    /// <summary>
    /// Pełny potok: dostawcy + źródła akcji (np. własne) → filtr uprawnień i stanu → dostosowania (<see cref="IActionCustomizer"/>).
    /// Dostosowania działają na wyniku filtra, więc nigdy nie nadają uprawnień.
    /// </summary>
    Task<IReadOnlyList<ResourceAction>> ForAsync<TResource>(TResource resource, ActionContext context, CancellationToken cancellationToken);
}

internal sealed class ActionCatalog(IServiceProvider services) : IActionCatalog
{
    public IReadOnlyList<ResourceAction> For<TResource>(TResource resource, ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var definitions = services.GetServices<IActionProvider<TResource>>().SelectMany(p => p.GetActions(resource));
        return Filter(definitions, context);
    }

    public async Task<IReadOnlyList<ResourceAction>> ForAsync<TResource>(TResource resource, ActionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var definitions = services.GetServices<IActionProvider<TResource>>().SelectMany(p => p.GetActions(resource)).ToList();
        var type = services.GetService<ActionResourceTypes>()?.Find(typeof(TResource));
        if (type is null)
        {
            return Filter(definitions, context);
        }

        foreach (var source in services.GetServices<IActionDefinitionSource>())
        {
            definitions.AddRange(await source.GetAsync(type, resource!, cancellationToken).ConfigureAwait(false));
        }

        IReadOnlyList<ResourceAction> actions = Filter(definitions, context);
        foreach (var customizer in services.GetServices<IActionCustomizer>())
        {
            actions = await customizer.CustomizeAsync(type.Code, actions, cancellationToken).ConfigureAwait(false);
        }

        return actions;
    }

    private static List<ResourceAction> Filter(IEnumerable<ActionDefinition> definitions, ActionContext context)
    {
        var result = new List<ResourceAction>();
        foreach (var (action, permission, blockReason) in definitions)
        {
            if (blockReason is not null)
            {
                result.Add(action.Disabled(blockReason));
            }
            else if (permission is not null && !context.Has(permission))
            {
                result.Add(action.Disabled("Brak uprawnienia."));
            }
            else
            {
                result.Add(action);
            }
        }

        return result;
    }
}
