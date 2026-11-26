using NetArchTest.Rules;

namespace MojeKpir.Architecture.Tests;

/// <summary>Kierunek zależności: Domain &lt;- Application &lt;- Infrastructure/Api (CLAUDE.md, ADR-002).</summary>
public sealed class LayerDependencyTests
{
    public static TheoryData<string, string[]> ForbiddenLayerDependencies => new()
    {
        { Layers.DomainNamespace, [Layers.ApplicationNamespace, Layers.InfrastructureNamespace, Layers.ApiNamespace] },
        { Layers.ApplicationNamespace, [Layers.InfrastructureNamespace, Layers.ApiNamespace] },
        { Layers.InfrastructureNamespace, [Layers.ApiNamespace] },
    };

    [Theory]
    [MemberData(nameof(ForbiddenLayerDependencies))]
    public void Warstwa_NieZalezyOdWarstwWyzszych(string layer, string[] forbidden)
    {
        var assembly = Layers.ByName(layer);

        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Theory]
    [MemberData(nameof(ForbiddenLayerDependencies))]
    public void Warstwa_NieReferencjujeAssemblyWarstwWyzszych(string layer, string[] forbidden)
    {
        var references = Layers.ByName(layer).GetReferencedAssemblies().Select(name => name.Name ?? string.Empty);

        references.Where(forbidden.Contains).ShouldBeEmpty();
    }

    internal static string Describe(NetArchTest.Rules.TestResult result) =>
        "Typy naruszające regułę: " + string.Join(", ", (result.FailingTypes ?? []).Select(type => type.FullName));
}
