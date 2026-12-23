using NetArchTest.Rules;

namespace MojeKpir.Architecture.Tests;

/// <summary>ADR-028: biblioteka PDF jest wymienna — poza jednym adapterem nikt nie zna jej typów, a wyższe warstwy nie referencjują pakietu.</summary>
public sealed class PdfLibraryIsolationTests
{
    private const string Adapter = "MojeKpir.Infrastructure.Pdf.QuestPdf";

    [Fact]
    public void PozaAdapterem_NiktNieUzywaQuestPdf()
    {
        var result = Types.InAssembly(typeof(Infrastructure.DependencyInjection).Assembly)
            .That().DoNotResideInNamespace(Adapter)
            .ShouldNot().HaveDependencyOnAny("QuestPDF")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(LayerDependencyTests.Describe(result));
    }

    [Fact]
    public void WyzszeWarstwy_NieReferencjujaPakietu()
    {
        foreach (var assembly in new[] { typeof(Domain.AssemblyReference).Assembly, typeof(Application.AssemblyReference).Assembly, typeof(Program).Assembly })
        {
            assembly.GetReferencedAssemblies().ShouldNotContain(a => a.Name == "QuestPDF", assembly.GetName().Name);
        }
    }
}
