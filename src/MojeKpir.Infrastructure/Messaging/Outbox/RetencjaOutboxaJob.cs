using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Messaging.Outbox;

/// <summary>
/// Usuwa dawno przetworzone zdarzenia razem z ich znacznikami konsumentów (ADR-008, ADR-106). Zdarzenia czekające i wstrzymane (dead-letter) zostają zawsze.
/// Znacznik można skasować tylko razem ze zdarzeniem — bez niego ponowna dostawa wykonałaby obsługę drugi raz.
/// </summary>
internal sealed partial class RetencjaOutboxaJob(IServiceScopeFactory scopes, IOptions<OutboxOptions> options, TimeProvider time, ILogger<RetencjaOutboxaJob> logger) : IRecurringJob
{
    public string Name => "outbox-retencja";

    public string CronExpression => options.Value.RetencjaCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        if (options.Value.RetencjaDni <= 0)
        {
            return;
        }

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var granica = time.GetUtcNow().AddDays(-options.Value.RetencjaDni);
        var porcja = Math.Max(1, options.Value.RetencjaPorcja);
        var razem = 0L;
        int usuniete;
        do
        {
            // Małe porcje, każda w osobnej instrukcji: krótkie blokady i brak wielkiej transakcji.
            usuniete = await db.Database.ExecuteSqlAsync(
                $"""
                WITH stare AS (
                    SELECT id FROM outbox_messages WHERE processed_at < {granica} AND dead_lettered_at IS NULL ORDER BY processed_at LIMIT {porcja} FOR UPDATE SKIP LOCKED),
                znaczniki AS (DELETE FROM inbox_consumed i USING stare s WHERE i.message_id = s.id)
                DELETE FROM outbox_messages o USING stare s WHERE o.id = s.id
                """, cancellationToken).ConfigureAwait(false);
            razem += usuniete;
        }
        while (usuniete == porcja);

        if (razem > 0)
        {
            LogUsuniete(razem, options.Value.RetencjaDni);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Usunięto {Liczba} zdarzeń outbox przetworzonych ponad {Dni} dni temu")]
    private partial void LogUsuniete(long liczba, int dni);
}
