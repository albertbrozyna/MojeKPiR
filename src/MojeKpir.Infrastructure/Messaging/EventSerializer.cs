using System.Text.Json;
using System.Text.Json.Serialization;
using MojeKpir.Domain.SharedKernel.Events;

namespace MojeKpir.Infrastructure.Messaging;

public sealed class EventSerializer(EventContractRegistry registry)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public (string Name, string Payload) Serialize(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var type = domainEvent.GetType();
        return (registry.NameOf(type), JsonSerializer.Serialize(domainEvent, type, Options));
    }

    public IDomainEvent Deserialize(string name, string payload)
    {
        var type = registry.TypeOf(name);
        return (IDomainEvent)(JsonSerializer.Deserialize(payload, type, Options)
            ?? throw new InvalidOperationException($"Pusty ładunek zdarzenia '{name}'."));
    }
}
