using NetArchTest.Rules;

namespace MojeKpir.Architecture.Tests;

/// <summary>Domain i Application nie zależą od infrastruktury technicznej (EF, ASP.NET Core, serializacja, baza, harmonogram).</summary>
public sealed class ForbiddenDependencyTests
{
    private static readonly string[] InfrastructureFrameworks =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "System.Text.Json",
        "Newtonsoft.Json",
        "Npgsql",
        "Dapper",
        "Quartz",
    ];

    public static TheoryData<string> CoreLayers => [Layers.DomainNamespace, Layers.ApplicationNamespace];

    [Theory]
    [MemberData(nameof(CoreLayers))]
    public void WarstwaRdzenia_NieUzywaFrameworkowInfrastruktury(string layer)
    {
        var result = Types.InAssembly(Layers.ByName(layer))
            .ShouldNot().HaveDependencyOnAny(InfrastructureFrameworks)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(LayerDependencyTests.Describe(result));
    }

    [Theory]
    [MemberData(nameof(CoreLayers))]
    public void WarstwaRdzenia_NieReferencjujeAssemblyFrameworkowInfrastruktury(string layer)
    {
        var references = Layers.ByName(layer).GetReferencedAssemblies().Select(name => name.Name ?? string.Empty);

        references.Where(IsInfrastructureFramework).ShouldBeEmpty();
    }

    [Fact]
    public void Domena_NieUzywaMicrosoftExtensions()
    {
        var result = Types.InAssembly(Layers.Domain)
            .ShouldNot().HaveDependencyOnAny("Microsoft.Extensions")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(LayerDependencyTests.Describe(result));
        Layers.Domain.GetReferencedAssemblies()
            .Select(name => name.Name ?? string.Empty)
            .Where(name => name.StartsWith("Microsoft.Extensions", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    private static bool IsInfrastructureFramework(string assemblyName) =>
        InfrastructureFrameworks.Any(prefix => assemblyName.StartsWith(prefix, StringComparison.Ordinal));
}
