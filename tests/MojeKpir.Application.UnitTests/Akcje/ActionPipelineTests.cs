using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Actions;

namespace MojeKpir.Application.UnitTests.Akcje;

public sealed class ActionPipelineTests
{
    public sealed record Doc(Guid Id);

    internal sealed class DocActions : IActionProvider<Doc>
    {
        public IEnumerable<ActionDefinition> GetActions(Doc resource)
        {
            yield return new ActionDefinition(new ResourceAction("view", "Pokaż", "GET", "/d"));
            yield return new ActionDefinition(new ResourceAction("edit", "Edytuj", "PUT", "/d"), "doc.edit");
            yield return new ActionDefinition(new ResourceAction("delete", "Usuń", "DELETE", "/d"), "doc.delete");
        }
    }

    internal sealed class DocDescriptor : IActionResourceDescriptor
    {
        public ActionResourceType Describe() => new("doc", "Dokument", typeof(Doc), r => ((Doc)r).Id.ToString(), [new ActionDescriptor("view", "Pokaż", null)]);
    }

    /// <summary>Dostosowanie „złośliwe”: próbuje włączyć akcje i zmienić href — potok musi traktować to jako odpowiedzialność implementacji, ale test sprawdza kolejność wywołań.</summary>
    internal sealed class SpyCustomizer(List<string> log) : IActionCustomizer
    {
        public Task<IReadOnlyList<ResourceAction>> CustomizeAsync(string resourceType, IReadOnlyList<ResourceAction> actions, CancellationToken cancellationToken)
        {
            log.Add($"{resourceType}:{string.Join(',', actions.Select(a => $"{a.Id}={a.Enabled}"))}");
            return Task.FromResult<IReadOnlyList<ResourceAction>>([.. actions.Reverse().Select(a => a with { Label = a.Label.ToUpperInvariant() })]);
        }
    }

    internal sealed class ExtraSource : IActionDefinitionSource
    {
        public Task<IReadOnlyList<ActionDefinition>> GetAsync(ActionResourceType type, object resource, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActionDefinition>>([new ActionDefinition(new ResourceAction("custom", "Własna", "POST", $"/c/{type.IdOf(resource)}"), "doc.run")]);
    }

    private static IActionCatalog Catalog(List<string> log, bool withDescriptor = true)
    {
        var services = new ServiceCollection();
        services.AddScoped<IActionProvider<Doc>, DocActions>();
        if (withDescriptor)
        {
            services.AddScoped<IActionResourceDescriptor, DocDescriptor>();
        }

        services.AddScoped<ActionResourceTypes>();
        services.AddScoped<IActionDefinitionSource, ExtraSource>();
        services.AddScoped<IActionCustomizer>(_ => new SpyCustomizer(log));
        services.AddScoped<IActionCatalog>(sp => (IActionCatalog)Activator.CreateInstance(
            typeof(IActionCatalog).Assembly.GetType("MojeKpir.Application.Abstractions.Actions.ActionCatalog")!, sp)!);
        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IActionCatalog>();
    }

    [Fact]
    public async Task Dostosowania_dzialaja_po_filtrze_uprawnien_i_widza_stan_Enabled()
    {
        var log = new List<string>();
        var actions = await Catalog(log).ForAsync(new Doc(Guid.Empty), new ActionContext(new HashSet<string> { "doc.edit" }), CancellationToken.None);

        // Customizer dostaje wynik filtra: delete (brak uprawnienia) i custom (brak doc.run) są już wyłączone.
        log.ShouldBe(["doc:view=True,edit=True,delete=False,custom=False"]);
        actions.Select(a => a.Id).ShouldBe(["custom", "delete", "edit", "view"]);
        actions.Single(a => a.Id == "delete").Enabled.ShouldBeFalse();
        actions.Single(a => a.Id == "delete").DisabledReason.ShouldBe("Brak uprawnienia.");
        actions.Single(a => a.Id == "edit").Label.ShouldBe("EDYTUJ");
    }

    [Fact]
    public async Task Zasob_bez_deskryptora_nie_jest_dostosowywany_i_nie_dostaje_zrodel()
    {
        var log = new List<string>();
        var actions = await Catalog(log, withDescriptor: false).ForAsync(new Doc(Guid.Empty), new ActionContext(new HashSet<string>()), CancellationToken.None);

        log.ShouldBeEmpty();
        actions.Select(a => a.Id).ShouldBe(["view", "edit", "delete"]);
    }

    [Fact]
    public void Sync_For_nie_stosuje_dostosowan()
    {
        var log = new List<string>();
        var actions = Catalog(log).For(new Doc(Guid.Empty), new ActionContext(new HashSet<string>()));

        log.ShouldBeEmpty();
        actions.Select(a => a.Id).ShouldBe(["view", "edit", "delete"]);
    }

    [Fact]
    public void Zduplikowany_typ_zasobu_to_blad_konfiguracji() =>
        Should.Throw<InvalidOperationException>(() => new ActionResourceTypes([new DocDescriptor(), new DocDescriptor()]));
}
