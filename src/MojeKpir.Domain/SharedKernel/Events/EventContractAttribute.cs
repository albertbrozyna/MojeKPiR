namespace MojeKpir.Domain.SharedKernel.Events;

/// <summary>Stabilna nazwa i wersja kontraktu zdarzenia (serializacja w outboxie).</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class EventContractAttribute(string name, int version) : Attribute
{
    public string Name { get; } = name;

    public int Version { get; } = version;
}
