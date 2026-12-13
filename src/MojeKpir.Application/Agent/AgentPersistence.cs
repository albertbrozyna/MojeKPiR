using MojeKpir.Domain.Agent;

namespace MojeKpir.Application.Agent;

/// <summary>Cele szyfrowania sesji agenta (AAD) — używane też przy re-szyfrowaniu po rotacji DEK.</summary>
public static class AgentPurposes
{
    public const string Transkrypt = "agent-transkrypt";
    public const string Plan = "agent-plan";
}

public interface ISesjaAgentaRepository
{
    void Add(SesjaAgenta sesja);

    void Remove(SesjaAgenta sesja);

    /// <summary>Sesja bieżącego użytkownika (cudza = <c>null</c>; izolację firm zapewnia RLS).</summary>
    Task<SesjaAgenta?> GetAsync(SesjaAgentaId id, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SesjaAgenta>> ListAsync(Guid userId, int limit, CancellationToken cancellationToken);

    Task<int> CountAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Usuwa sesje w stanach niewymagających decyzji, nieaktywne po <paramref name="przed"/>. Stany niepotwierdzone nigdy nie są usuwane.</summary>
    Task<int> RemoveExpiredAsync(DateTimeOffset przed, CancellationToken cancellationToken);
}
