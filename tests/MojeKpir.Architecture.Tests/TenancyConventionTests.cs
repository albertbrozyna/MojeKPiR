using System.Reflection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Architecture.Tests;

/// <summary>Konwencje tenancy (SPEC §5, ADR-015/016): obowiązkowe uprawnienie dla żądań tenantowych, kody z katalogu.</summary>
public sealed class TenancyConventionTests
{
    private static IEnumerable<Type> RequestTypes() =>
        typeof(ITenantScoped).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false }
                && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)));

    [Fact]
    public void Zadania_ITenantScoped_maja_obowiazkowy_RequiresPermission()
    {
        var missing = RequestTypes()
            .Where(t => typeof(ITenantScoped).IsAssignableFrom(t) && t.GetCustomAttribute<RequiresPermissionAttribute>() is null)
            .Select(t => t.Name);

        missing.ShouldBeEmpty();
    }

    [Fact]
    public void RequiresPermission_wskazuje_kody_istniejace_w_katalogu()
    {
        var catalog = new PermissionCatalog(
            typeof(ITenantScoped).Assembly.GetTypes()
                .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IPermissionProvider).IsAssignableFrom(t))
                .Select(t => (IPermissionProvider)Activator.CreateInstance(t)!));

        var unknown = RequestTypes()
            .Select(t => (Type: t, Attribute: t.GetCustomAttribute<RequiresPermissionAttribute>()))
            .Where(x => x.Attribute is not null && !catalog.Contains(x.Attribute.Code))
            .Select(x => $"{x.Type.Name}: {x.Attribute!.Code}");

        unknown.ShouldBeEmpty();
    }

    [Fact]
    public void IgnoreFilter_jest_uzywany_tylko_w_przestrzeniach_Jobs_lub_System()
    {
        var srcDir = Path.Combine(RepositoryRoot.Path, "src");
        var offending = Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains(".IgnoreFilter(", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Jobs{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}System{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(Path.GetFileName);

        offending.ShouldBeEmpty();
    }
}
