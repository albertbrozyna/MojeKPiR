using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using MojeKpir.Application;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Messaging.Outbox;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing.Postgres;

namespace MojeKpir.Infrastructure.IntegrationTests;

public sealed class PgFixture : PostgresFixture, IAsyncLifetime;

public readonly record struct WidgetId(Guid Value) : IStronglyTypedId;

[EventContract("widget.created", 1)]
public sealed record WidgetCreated(Guid WidgetId) : IDomainEvent;

public sealed class Widget : AggregateRoot<WidgetId>
{
    public Widget(WidgetId id)
        : base(id) => Raise(new WidgetCreated(id.Value));
}

internal sealed class WidgetConfiguration : IEntityTypeConfiguration<Widget>
{
    public void Configure(EntityTypeBuilder<Widget> builder)
    {
        builder.ToTable("widgets");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasConversion(id => id.Value, v => new WidgetId(v));
    }
}

public sealed class EventRecorder
{
    public ConcurrentBag<Guid> Handled { get; } = [];

    public bool Fail { get; set; }
}

internal sealed class WidgetCreatedHandler(EventRecorder recorder) : IEventHandler<WidgetCreated>
{
    public Task Handle(WidgetCreated domainEvent, CancellationToken cancellationToken)
    {
        if (recorder.Fail)
        {
            throw new InvalidOperationException("sekretny-szczegol");
        }

        recorder.Handled.Add(domainEvent.WidgetId);
        return Task.CompletedTask;
    }
}

public sealed class OutboxTests(PgFixture pg) : IClassFixture<PgFixture>, IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly EventRecorder _recorder = new();
    private ServiceProvider _sp = null!;

    public async ValueTask InitializeAsync()
    {
        await pg.ExecuteAsOwnerAsync("""
            CREATE TABLE IF NOT EXISTS widgets (id uuid PRIMARY KEY);
            GRANT SELECT, INSERT ON widgets TO mojekpir_app;
            TRUNCATE outbox_messages, inbox_consumed;
            """);

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:App"] = pg.AppConnectionString,
            ["Outbox:BackoffBase"] = "00:00:10",
            ["Outbox:MaxAttempts"] = "3",
        }).Build();
        var catalog = ModuleCatalog.Create(config, typeof(OutboxTests).Assembly);

        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.None));
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton(_recorder);
        services.AddApplication(config, catalog);
        services.AddInfrastructure(config, catalog);
        _sp = services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync() => await _sp.DisposeAsync();

    private async Task CreateWidgetAsync(bool commit = true)
    {
        using var scope = _sp.CreateScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await uow.BeginAsync(TestContext.Current.CancellationToken);
        db.Add(new Widget(new WidgetId(Guid.CreateVersion7())));
        if (commit)
        {
            await uow.CommitAsync(TestContext.Current.CancellationToken);
        }
        else
        {
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            await uow.RollbackAsync(TestContext.Current.CancellationToken);
        }
    }

    private async Task<List<OutboxMessage>> MessagesAsync()
    {
        using var scope = _sp.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<OutboxMessage>().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Event_is_written_in_same_transaction_and_rollback_leaves_nothing()
    {
        await CreateWidgetAsync(commit: false);
        (await MessagesAsync()).ShouldBeEmpty();

        await CreateWidgetAsync();
        var messages = await MessagesAsync();
        messages.Count.ShouldBe(1);
        messages[0].EventType.ShouldBe("widget.created.v1");
        messages[0].ProcessedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Message_is_handled_once_and_redelivery_is_skipped_by_inbox()
    {
        await CreateWidgetAsync();
        var runner = _sp.GetRequiredService<OutboxRunner>();

        (await runner.RunOnceAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        _recorder.Handled.Count.ShouldBe(1);
        (await MessagesAsync())[0].ProcessedAt.ShouldNotBeNull();
        (await runner.RunOnceAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        // ponowne dostarczenie tej samej wiadomości
        await pg.ExecuteAsOwnerAsync("UPDATE outbox_messages SET processed_at = NULL");
        await runner.RunOnceAsync(TestContext.Current.CancellationToken);
        _recorder.Handled.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Failure_backs_off_then_dead_letters_without_leaking_details()
    {
        await CreateWidgetAsync();
        _recorder.Fail = true;
        var runner = _sp.GetRequiredService<OutboxRunner>();

        await runner.RunOnceAsync(TestContext.Current.CancellationToken);
        var first = (await MessagesAsync())[0];
        first.Attempts.ShouldBe(1);
        first.NextAttemptAt.ShouldBe(_time.GetUtcNow().AddSeconds(10));
        first.LastError!.ShouldNotContain("sekretny");

        (await runner.RunOnceAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        _time.Advance(TimeSpan.FromMinutes(1));
        await runner.RunOnceAsync(TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(1));
        await runner.RunOnceAsync(TestContext.Current.CancellationToken);

        var last = (await MessagesAsync())[0];
        last.Attempts.ShouldBe(3);
        last.DeadLetteredAt.ShouldNotBeNull();
        _time.Advance(TimeSpan.FromHours(1));
        (await runner.RunOnceAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task Parallel_runners_handle_each_message_once()
    {
        for (var i = 0; i < 20; i++)
        {
            await CreateWidgetAsync();
        }

        var runner = _sp.GetRequiredService<OutboxRunner>();
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => runner.RunOnceAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken)));
        await runner.RunOnceAsync(TestContext.Current.CancellationToken);

        _recorder.Handled.Count.ShouldBe(20);
        _recorder.Handled.Distinct().Count().ShouldBe(20);
        (await MessagesAsync()).ShouldAllBe(m => m.ProcessedAt != null);
    }

    [Fact]
    public async Task Retencja_usuwa_stare_przetworzone_ze_znacznikami_a_zostawia_swieze_czekajace_i_wstrzymane()
    {
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < 7; i++)
        {
            await CreateWidgetAsync();
        }

        await _sp.GetRequiredService<OutboxRunner>().RunOnceAsync(ct);
        var id = (await MessagesAsync()).Select(m => m.Id).Order().ToList();
        await pg.ExecuteAsOwnerAsync($"""
            UPDATE outbox_messages SET processed_at = '2025-11-01Z';
            UPDATE outbox_messages SET processed_at = '2025-12-20Z' WHERE id = '{id[0]}';
            UPDATE outbox_messages SET processed_at = NULL WHERE id = '{id[1]}';
            UPDATE outbox_messages SET dead_lettered_at = '2025-11-01Z' WHERE id = '{id[2]}';
            """);
        _sp.GetRequiredService<IOptions<OutboxOptions>>().Value.RetencjaPorcja = 2; // cztery stare = dwie pełne porcje i pusta
        var job = _sp.GetServices<MojeKpir.Application.Abstractions.Jobs.IRecurringJob>().Single(j => j.Name == "outbox-retencja");

        await job.ExecuteAsync(ct);

        (await MessagesAsync()).Select(m => m.Id).Order().ShouldBe(id.Take(3));
        using var scope = _sp.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<InboxConsumed>().Select(i => i.MessageId).Distinct().ToListAsync(ct)).Order().ShouldBe(id.Take(3));
    }

    [Fact]
    public async Task Metryki_licza_wynik_obslugi_oraz_dlugosc_i_wiek_kolejki()
    {
        var ct = TestContext.Current.CancellationToken;
        var wyniki = new ConcurrentBag<string>();
        var kolejka = new ConcurrentDictionary<string, double>();
        using var listener = new System.Diagnostics.Metrics.MeterListener();
        var miernik = _sp.GetRequiredService<OutboxMetryki>();
        listener.InstrumentPublished = (i, l) =>
        {
            if (i.Name.StartsWith("mojekpir.outbox.", StringComparison.Ordinal) && miernik.Nalezy(i))
            {
                l.EnableMeasurementEvents(i);
            }
        };
        listener.SetMeasurementEventCallback<double>((i, v, tagi, _) => Zapisz(i.Name, v, tagi));
        listener.SetMeasurementEventCallback<long>((i, v, tagi, _) => Zapisz(i.Name, v, tagi));
        listener.Start();
        void Zapisz(string nazwa, double wartosc, ReadOnlySpan<KeyValuePair<string, object?>> tagi)
        {
            if (nazwa != OutboxMetryki.Obsluga)
            {
                kolejka[nazwa] = wartosc;
                return;
            }

            foreach (var t in tagi)
            {
                if (t.Key == "wynik")
                {
                    wyniki.Add((string)t.Value!);
                }
            }
        }

        await CreateWidgetAsync();
        await pg.ExecuteAsOwnerAsync("UPDATE outbox_messages SET occurred_at = '2026-01-01 11:59:00Z'");
        _recorder.Fail = true;
        var runner = _sp.GetRequiredService<OutboxRunner>();
        await runner.RunOnceAsync(ct);
        listener.RecordObservableInstruments();
        kolejka[OutboxMetryki.Oczekujace].ShouldBe(1);
        kolejka[OutboxMetryki.Opoznienie].ShouldBe(60);

        _recorder.Fail = false;
        _time.Advance(TimeSpan.FromMinutes(1));
        await runner.RunOnceAsync(ct);
        _time.Advance(TimeSpan.FromMinutes(1));
        await runner.RunOnceAsync(ct);
        listener.RecordObservableInstruments();

        kolejka[OutboxMetryki.Oczekujace].ShouldBe(0);
        kolejka[OutboxMetryki.Opoznienie].ShouldBe(0);
        wyniki.Order().ShouldBe(["blad", "ok"]);
    }

    [Fact]
    public void Options_are_bound_from_configuration() =>
        _sp.GetRequiredService<IOptions<OutboxOptions>>().Value.MaxAttempts.ShouldBe(3);
}
