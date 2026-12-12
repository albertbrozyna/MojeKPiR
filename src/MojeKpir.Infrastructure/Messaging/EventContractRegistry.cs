using System.Reflection;
using MojeKpir.Domain.SharedKernel.Events;

namespace MojeKpir.Infrastructure.Messaging;

/// <summary>Mapowanie typ zdarzenia ↔ <c>nazwa.vN</c> na podstawie <see cref="EventContractAttribute"/>. Duplikat nazwy = błąd startu.</summary>
public sealed class EventContractRegistry
{
    private readonly Dictionary<string, Type> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, string> _byType = [];

    public EventContractRegistry(IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        foreach (var type in assemblies.Distinct().SelectMany(a => a.GetTypes()))
        {
            var attribute = type.GetCustomAttribute<EventContractAttribute>();
            if (attribute is null || !typeof(IDomainEvent).IsAssignableFrom(type))
            {
                continue;
            }

            var name = $"{attribute.Name}.v{attribute.Version}";
            if (!_byName.TryAdd(name, type))
            {
                throw new InvalidOperationException($"Duplikat kontraktu zdarzenia '{name}': {_byName[name].Name} i {type.Name}.");
            }

            _byType[type] = name;
        }
    }

    /// <summary>Nazwy wszystkich zarejestrowanych kontraktów (<c>nazwa.vN</c>), posortowane.</summary>
    public IReadOnlyList<string> Names => [.. _byName.Keys.Order(StringComparer.Ordinal)];

    public string NameOf(Type eventType) =>
        _byType.TryGetValue(eventType, out var name)
            ? name
            : throw new InvalidOperationException($"Zdarzenie {eventType.Name} nie ma atrybutu [EventContract].");

    public Type TypeOf(string name) =>
        _byName.TryGetValue(name, out var type)
            ? type
            : throw new InvalidOperationException($"Nieznany kontrakt zdarzenia '{name}'.");
}
