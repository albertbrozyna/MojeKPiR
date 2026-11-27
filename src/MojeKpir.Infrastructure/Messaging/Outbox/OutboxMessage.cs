namespace MojeKpir.Infrastructure.Messaging.Outbox;

public sealed class OutboxMessage
{
    public Guid Id { get; set; }

    /// <summary>Nazwa kontraktu zdarzenia w formacie <c>nazwa.vN</c>.</summary>
    public string EventType { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    public Guid? TenantId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }

    public DateTimeOffset? DeadLetteredAt { get; set; }

    /// <summary>Typ i skrócony komunikat błędu — bez danych wrażliwych.</summary>
    public string? LastError { get; set; }
}

/// <summary>Rejestr zdarzeń już obsłużonych przez danego konsumenta (idempotencja).</summary>
public sealed class InboxConsumed
{
    public Guid MessageId { get; set; }

    public string Consumer { get; set; } = string.Empty;

    public DateTimeOffset ConsumedAt { get; set; }
}
