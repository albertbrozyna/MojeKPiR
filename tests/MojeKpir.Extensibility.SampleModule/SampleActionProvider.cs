using MojeKpir.Application.Abstractions.Actions;

namespace MojeKpir.Extensibility.SampleModule;

internal sealed class SampleActionProvider : IActionProvider<SampleResource>
{
    public IEnumerable<ActionDefinition> GetActions(SampleResource resource)
    {
        yield return new ActionDefinition(new ResourceAction("sample.echo", "Echo", "GET", "/api/v1/sample/ping"));
    }
}
