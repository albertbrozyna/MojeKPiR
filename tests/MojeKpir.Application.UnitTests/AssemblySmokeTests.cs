namespace MojeKpir.Application.UnitTests;

public sealed class AssemblySmokeTests
{
    [Fact]
    public void AssemblyReference_WskazujeAssemblyAplikacji() =>
        AssemblyReference.Assembly.GetName().Name.ShouldBe("MojeKpir.Application");
}
