namespace MojeKpir.Application.Abstractions.Persistence;

/// <summary>Generator identyfikatorów (UUIDv7, ADR-007). Domena przyjmuje Id w fabryce.</summary>
public interface IIdGenerator
{
    Guid NewId();
}

public sealed class GuidV7IdGenerator : IIdGenerator
{
    public Guid NewId() => Guid.CreateVersion7();
}
