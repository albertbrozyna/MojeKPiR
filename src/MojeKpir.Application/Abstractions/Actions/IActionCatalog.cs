using Microsoft.Extensions.DependencyInjection;

namespace MojeKpir.Application.Abstractions.Actions;

public interface IActionCatalog
{
    IReadOnlyList<ResourceAction> For<TResource>(TResource resource, ActionContext context);
}

internal sealed class ActionCatalog(IServiceProvider services) : IActionCatalog
{
    public IReadOnlyList<ResourceAction> For<TResource>(TResource resource, ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = new List<ResourceAction>();
        foreach (var provider in services.GetServices<IActionProvider<TResource>>())
        {
            foreach (var (action, permission, blockReason) in provider.GetActions(resource))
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
        }

        return result;
    }
}
