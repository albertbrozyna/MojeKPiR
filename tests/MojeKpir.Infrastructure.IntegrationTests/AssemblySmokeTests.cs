namespace MojeKpir.Infrastructure.IntegrationTests;

/// <summary>Szkielet projektu testów integracyjnych infrastruktury; testy na PostgreSQL (Testcontainers) od etapu 01c.</summary>
public sealed class AssemblySmokeTests
{
    [Fact]
    public void AssemblyReference_WskazujeAssemblyInfrastruktury() =>
        AssemblyReference.Assembly.GetName().Name.ShouldBe("MojeKpir.Infrastructure");
}
