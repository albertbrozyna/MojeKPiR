using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Security;

/// <summary>Komenda niewpisywana do audytu (np. czysto techniczna); powód jest obowiązkowy.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class NieAudytowaneAttribute(string powod) : Attribute
{
    public string Powod { get; } = powod;
}

/// <summary>Żądanie/odpowiedź wskazujące zasób, którego dotyczy akcja (typ + identyfikator) w audycie.</summary>
public interface IAuditSubject
{
    string ResourceType { get; }

    string ResourceId { get; }
}

public enum AuditActorType
{
    Anonymous = 0,
    User = 1,
    ApiKey = 2,
    System = 3,

    /// <summary>Operator biura rachunkowego działający w firmie klienta (ADR-063); id biura w <see cref="AuditRecord.OfficeId"/>.</summary>
    OfficeOperator = 4,
}

public enum AuditOutcome
{
    Success = 1,
    Failure = 2,
}

public sealed record AuditRecord(
    AuditActorType ActorType,
    Guid? ActorId,
    string Action,
    string? ResourceType,
    string? ResourceId,
    AuditOutcome Outcome,
    string? OutcomeCode,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>>? Before,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>>? After,
    Guid? OfficeId = null);

public sealed record AuditEntryDto(
    Guid Id, long Seq, DateTimeOffset OccurredAt, string ActorType, Guid? ActorId, string? Ip, string Action,
    string? ResourceType, string? ResourceId, string Outcome, string? OutcomeCode, string? Before, string? After, string Hash, Guid? BiuroId = null);

public sealed record AuditQuery(
    DateTimeOffset? From, DateTimeOffset? To, Guid? ActorId, string? Action, string? ResourceType, string? ResourceId, long? BeforeSeq, int Limit, string? ActorType = null);

public sealed record AuditVerification(bool Ok, long CheckedEntries, long? BrokenSeq, string? Reason);

/// <summary>Dziennik audytu z łańcuchem hashy (per tenant; zdarzenia instancji w łańcuchu bez tenanta).</summary>
public interface IAuditLog
{
    /// <summary>Zapis w bieżącej transakcji (razem ze zmianą).</summary>
    Task AppendAsync(AuditRecord record, CancellationToken cancellationToken);

    /// <summary>Zapis w osobnej transakcji (wpisy porażek, które nie mogą zostać wycofane razem z komendą).</summary>
    Task AppendIndependentAsync(AuditRecord record, TenantId? tenant, Guid? actorId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditEntryDto>> QueryAsync(AuditQuery query, CancellationToken cancellationToken);

    Task<AuditEntryDto?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<AuditVerification> VerifyAsync(long? fromSeq, long? toSeq, CancellationToken cancellationToken);
}

/// <summary>Różnice właściwości zmienianych encji (przed zapisem) z maskowaniem pól <see cref="WrazliweAttribute"/>.</summary>
public interface IAuditChangeCollector
{
    AuditChanges Collect();
}

public sealed record AuditChanges(
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>> Before,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>> After);
