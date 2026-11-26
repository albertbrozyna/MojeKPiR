using MojeKpir.Application.Abstractions.Messaging;

namespace MojeKpir.Architecture.Tests;

/// <summary>Konwencje 01b: handlery sealed i internal, nazwy zgodne z rolą, IEndpoint tylko w Api, brak handlerów w Api/Infrastructure.</summary>
public sealed class CqrsConventionTests
{
    private static IEnumerable<Type> Handlers() =>
        MojeKpir.Application.AssemblyReference.Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false }
                && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)));

    [Fact]
    public void Handlery_SaSealedIInternalIMajaPoprawneNazwy()
    {
        foreach (var type in Handlers())
        {
            type.IsSealed.ShouldBeTrue($"{type.Name} musi być sealed");
            type.IsPublic.ShouldBeFalse($"{type.Name} musi być internal");
            type.Name.ShouldEndWith("Handler");
        }
    }

    [Fact]
    public void IEndpoint_JestImplementowanyTylkoWApi()
    {
        foreach (var assembly in new[] { Layers.ByName(Layers.DomainNamespace), Layers.ByName(Layers.ApplicationNamespace) })
        {
            assembly.GetTypes().Where(t => t.GetInterfaces().Any(i => i.Name == "IEndpoint")).ShouldBeEmpty();
        }
    }

    [Fact]
    public void ApiIInfrastructure_NieZawierajaHandlerow()
    {
        foreach (var name in new[] { "MojeKpir.Api", "MojeKpir.Infrastructure" })
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name)
                ?? System.Reflection.Assembly.Load(name);
            assembly.GetTypes()
                .Where(t => t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)))
                .ShouldBeEmpty();
        }
    }
}
