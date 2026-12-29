using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Messaging.Outbox;

/// <summary>
/// Przetwarza wiadomości outboxa: każda w osobnej transakcji (<c>FOR UPDATE SKIP LOCKED</c>), konsumenci idempotentni przez inbox.
/// Błąd → backoff wykładniczy, po <see cref="OutboxOptions.MaxAttempts"/> próbach dead-letter.
/// </summary>
public sealed partial class OutboxRunner(
    IServiceScopeFactory scopes,
    EventSerializer serializer,
    TimeProvider time,
    IOptions<OutboxOptions> options,
    OutboxMetryki metryki,
    ILogger<OutboxRunner> logger)
{
    private static readonly ConcurrentDictionary<Type, Func<object, IDomainEvent, CancellationToken, Task>> Invokers = new();
    private long? _pomiar;

    /// <summary>Przetwarza do <see cref="OutboxOptions.BatchSize"/> wiadomości; zwraca liczbę obsłużonych prób.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var processed = 0;
        await ZmierzKolejkeAsync(cancellationToken).ConfigureAwait(false);
        while (processed < options.Value.BatchSize && await ProcessNextAsync(cancellationToken).ConfigureAwait(false))
        {
            processed++;
        }

        return processed;
    }

    /// <summary>Długość i wiek kolejki, nie częściej niż co <see cref="OutboxOptions.PomiarKolejki"/> (indeks częściowy obejmuje tylko czekające).</summary>
    private async Task ZmierzKolejkeAsync(CancellationToken ct)
    {
        if (_pomiar is { } ostatni && time.GetElapsedTime(ostatni) < options.Value.PomiarKolejki)
        {
            return;
        }

        _pomiar = time.GetTimestamp();
        using var scope = scopes.CreateScope();
        var czekajace = scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<OutboxMessage>().Where(m => m.ProcessedAt == null && m.DeadLetteredAt == null);
        var stan = await czekajace.GroupBy(_ => 1).Select(g => new { Liczba = g.LongCount(), Najstarsze = g.Min(m => m.OccurredAt) }).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        metryki.UstawKolejke(stan?.Liczba ?? 0, stan is null ? TimeSpan.Zero : time.GetUtcNow() - stan.Najstarsze);
    }

    private async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        var start = time.GetTimestamp();
        Guid id;
        string eventType;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            var now = time.GetUtcNow();

            var batch = await db.Set<OutboxMessage>()
                .FromSql($"""
                    SELECT *, xmin FROM outbox_messages
                    WHERE processed_at IS NULL AND dead_lettered_at IS NULL AND next_attempt_at <= {now}
                    ORDER BY occurred_at
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                    """)
                .ToListAsync(ct).ConfigureAwait(false);

            if (batch.Count == 0)
            {
                return false;
            }

            var message = batch[0];
            id = message.Id;
            eventType = message.EventType;

            try
            {
                var domainEvent = serializer.Deserialize(message.EventType, message.Payload);
                await DispatchAsync(scope.ServiceProvider, db, message.Id, domainEvent, ct).ConfigureAwait(false);
                message.ProcessedAt = now;
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                await tx.CommitAsync(ct).ConfigureAwait(false);
                metryki.Zapisz(eventType, "ok", time.GetElapsedTime(start));
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                LogFailed(ex, id, eventType);
            }
        }

        var wstrzymane = await RecordFailureAsync(id, ct).ConfigureAwait(false);
        metryki.Zapisz(eventType, wstrzymane ? "wstrzymane" : "blad", time.GetElapsedTime(start));
        return true;
    }

    private async Task DispatchAsync(IServiceProvider sp, AppDbContext db, Guid messageId, IDomainEvent domainEvent, CancellationToken ct)
    {
        var eventType = domainEvent.GetType();
        var handlerType = typeof(IEventHandler<>).MakeGenericType(eventType);
        var invoker = Invokers.GetOrAdd(eventType, CreateInvoker);
        var now = time.GetUtcNow();

        foreach (var handler in sp.GetServices(handlerType))
        {
            var consumer = handler!.GetType().FullName!;
            var inserted = await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO inbox_consumed (message_id, consumer, consumed_at) VALUES ({messageId}, {consumer}, {now}) ON CONFLICT DO NOTHING",
                ct).ConfigureAwait(false);
            if (inserted == 0)
            {
                continue;
            }

            await invoker(handler, domainEvent, ct).ConfigureAwait(false);
        }
    }

    private async Task<bool> RecordFailureAsync(Guid id, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = await db.Set<OutboxMessage>().FirstAsync(m => m.Id == id, ct).ConfigureAwait(false);
        var now = time.GetUtcNow();
        var opt = options.Value;

        message.Attempts++;
        message.LastError = "Błąd obsługi zdarzenia (szczegóły w logach).";
        var delaySeconds = Math.Min(opt.BackoffBase.TotalSeconds * Math.Pow(2, message.Attempts - 1), opt.BackoffMax.TotalSeconds);
        message.NextAttemptAt = now.AddSeconds(delaySeconds);
        if (message.Attempts >= opt.MaxAttempts)
        {
            message.DeadLetteredAt = now;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return message.DeadLetteredAt is not null;
    }

    private static Func<object, IDomainEvent, CancellationToken, Task> CreateInvoker(Type eventType)
    {
        var helper = typeof(OutboxRunner).GetMethod(nameof(Invoke), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .MakeGenericMethod(eventType);
        return (Func<object, IDomainEvent, CancellationToken, Task>)Delegate.CreateDelegate(typeof(Func<object, IDomainEvent, CancellationToken, Task>), helper);
    }

    private static Task Invoke<TEvent>(object handler, IDomainEvent domainEvent, CancellationToken ct)
        where TEvent : IDomainEvent =>
        ((IEventHandler<TEvent>)handler).Handle((TEvent)domainEvent, ct);

    [LoggerMessage(Level = LogLevel.Error, Message = "Błąd obsługi wiadomości outbox {MessageId} ({EventType})")]
    private partial void LogFailed(Exception ex, Guid messageId, string eventType);
}
