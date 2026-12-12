using MojeKpir.Extensions;

namespace MojeKpir.Architecture.Tests;

/// <summary>Kontrakt rozszerzeń jest niezależny od rdzenia i stabilny (ADR-045).</summary>
public sealed class ExtensionsAbstractionsTests
{
    [Fact]
    public void Abstractions_nie_referencjuje_zadnego_assembly_MojeKpir()
    {
        typeof(ExtensionContract).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .Where(n => n.StartsWith("MojeKpir.", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    [Fact]
    public void Rdzen_moze_referencjowac_Abstractions_ale_nie_odwrotnie()
    {
        Layers.Application.GetReferencedAssemblies().Select(a => a.Name).ShouldContain("MojeKpir.Extensions.Abstractions");
        Layers.Domain.GetReferencedAssemblies().Select(a => a.Name).ShouldNotContain("MojeKpir.Extensions.Abstractions");
    }

    [Fact]
    public void Wersja_kontraktu_ma_wersje_glowna_1()
    {
        ExtensionContract.Version.Major.ShouldBe(1);
    }
}
