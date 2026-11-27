using System.Reflection;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Architecture.Tests;

/// <summary>Reguły SharedKernel: zdarzenia to sealed record z typami prostymi, ID to readonly record struct, VO są niemutowalne.</summary>
public sealed class SharedKernelTests
{
    private static readonly Assembly Domain = MojeKpir.Domain.AssemblyReference.Assembly;

    private static IEnumerable<Type> Implementing<T>() =>
        Domain.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(T).IsAssignableFrom(t));

    [Fact]
    public void ZdarzeniaDomenowe_SaSealedRecordZTypamiProstymi()
    {
        var allowed = new[] { typeof(Guid), typeof(string), typeof(decimal), typeof(DateOnly), typeof(int), typeof(long), typeof(bool) };

        foreach (var type in Implementing<IDomainEvent>())
        {
            type.IsSealed.ShouldBeTrue($"{type.Name} musi być sealed");
            type.GetMethod("<Clone>$").ShouldNotBeNull($"{type.Name} musi być record");
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.Name != "EqualityContract"))
            {
                (allowed.Contains(p.PropertyType) || p.PropertyType.IsEnum || Nullable.GetUnderlyingType(p.PropertyType) is { } u && (allowed.Contains(u) || u.IsEnum))
                    .ShouldBeTrue($"{type.Name}.{p.Name} ma typ nieprosty");
            }
        }
    }

    [Fact]
    public void StronglyTypedId_ToReadonlyRecordStruct()
    {
        foreach (var type in Implementing<IStronglyTypedId>())
        {
            type.IsValueType.ShouldBeTrue(type.Name);
            type.GetCustomAttributes().Any(a => a.GetType().Name == "IsReadOnlyAttribute").ShouldBeTrue($"{type.Name} musi być readonly");
            type.GetMethod("PrintMembers", BindingFlags.NonPublic | BindingFlags.Instance).ShouldNotBeNull($"{type.Name} musi być record");
        }
    }

    [Fact]
    public void ValueObjecty_NieMajaPublicznychSetterow()
    {
        var vos = Domain.GetTypes().Where(t =>
            t.Namespace?.StartsWith("MojeKpir.Domain.SharedKernel", StringComparison.Ordinal) == true
            && t.IsPublic && t.GetMethod("PrintMembers", BindingFlags.NonPublic | BindingFlags.Instance) is not null
            && !typeof(IDomainEvent).IsAssignableFrom(t)
            && !typeof(IStronglyTypedId).IsAssignableFrom(t)
            && t.Namespace != "MojeKpir.Domain.SharedKernel.Results"); // Error to DTO z publicznym konstruktorem

        foreach (var type in vos)
        {
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var setter = p.SetMethod;
                (setter is null || !setter.IsPublic || setter.ReturnParameter.GetRequiredCustomModifiers().Any(m => m.Name == "IsExternalInit"))
                    .ShouldBeTrue($"{type.Name}.{p.Name} ma publiczny setter");
            }

            type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
                .Where(c => c.GetParameters().Length > 0)
                .ShouldBeEmpty($"{type.Name} ma publiczny konstruktor — używaj Create");
        }
    }
}
