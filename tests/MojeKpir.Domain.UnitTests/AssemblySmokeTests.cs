namespace MojeKpir.Domain.UnitTests;

public sealed class AssemblySmokeTests
{
    [Fact]
    public void AssemblyReference_WskazujeAssemblyDomeny() =>
        AssemblyReference.Assembly.GetName().Name.ShouldBe("MojeKpir.Domain");
}
