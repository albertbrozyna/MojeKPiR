using System.Reflection;

namespace MojeKpir.Architecture.Tests;

/// <summary>Konwencje danych domeny (ADR-007): kwoty jako decimal, daty jako DateOnly/DateTimeOffset, hermetyzacja encji.</summary>
public sealed class DomainPurityTests
{
    private const BindingFlags AllMembers =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Type[] FloatingPointTypes = [typeof(double), typeof(float)];

    [Fact]
    public void Domena_NieMaPolIWlasciwosciZmiennoprzecinkowych() =>
        MembersOfType(FloatingPointTypes).ShouldBeEmpty();

    [Fact]
    public void Domena_NieUzywaDateTime() =>
        MembersOfType([typeof(DateTime)]).ShouldBeEmpty();

    [Fact]
    public void EncjeIAgregaty_NieMajaPublicznychSetterow()
    {
        var violations = DomainTypes()
            .Where(IsEntityOrAggregate)
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(property => property.SetMethod is { IsPublic: true } setter && !IsInitOnly(setter))
                .Select(property => $"{type.FullName}.{property.Name}"));

        violations.ShouldBeEmpty();
    }

    private static IEnumerable<string> MembersOfType(Type[] forbidden) =>
        DomainTypes().SelectMany(type =>
            type.GetFields(AllMembers)
                .Where(field => IsForbidden(field.FieldType, forbidden))
                .Select(field => $"{type.FullName}.{field.Name}")
                .Concat(type.GetProperties(AllMembers)
                    .Where(property => IsForbidden(property.PropertyType, forbidden))
                    .Select(property => $"{type.FullName}.{property.Name}")));

    private static bool IsForbidden(Type type, Type[] forbidden) =>
        forbidden.Contains(Nullable.GetUnderlyingType(type) ?? type);

    private static bool IsEntityOrAggregate(Type type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            var name = current.IsGenericType ? current.Name[..current.Name.IndexOf('`', StringComparison.Ordinal)] : current.Name;
            if (name is "Entity" or "AggregateRoot")
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInitOnly(MethodInfo setter) =>
        setter.ReturnParameter.GetRequiredCustomModifiers().Any(modifier => modifier.FullName == "System.Runtime.CompilerServices.IsExternalInit");

    private static IEnumerable<Type> DomainTypes() =>
        Layers.Domain.GetTypes().Where(type => !type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), inherit: false));
}
