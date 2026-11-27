using MojeKpir.Application.ModuleName;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Application.UnitTests.ModuleName;

public sealed class ModuleNameModuleTests
{
    [Fact]
    public void Uprawnienia_modulu_buduja_poprawny_katalog()
    {
        var provider = (IPermissionProvider)Activator.CreateInstance(typeof(ModuleNameModule).Assembly.GetType("MojeKpir.Application.ModuleName.ModuleNamePermissionProvider")!)!;

        var catalog = new PermissionCatalog([provider]);

        catalog.Contains("module-resource.odczyt").ShouldBeTrue();
        catalog.ModulOf("module-resource.edytuj").ShouldBe("ModuleName");
    }
}
