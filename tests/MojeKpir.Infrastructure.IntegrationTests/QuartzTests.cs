using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MojeKpir.Application;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Modules;
using Quartz;

namespace MojeKpir.Infrastructure.IntegrationTests;

public static class QuartzJobCounter
{
    private static int _runs;

    public static int Runs => Volatile.Read(ref _runs);

    public static void Increment() => Interlocked.Increment(ref _runs);

    public static void Reset() => Volatile.Write(ref _runs, 0);
}

internal sealed class PingJob : IRecurringJob
{
    public string Name => "ping-job";

    public string CronExpression => "0 0 0 1 1 ? 2099"; // nigdy się nie odpala samoistnie; uruchamiany ręcznie w teście (TriggerJob)

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        QuartzJobCounter.Increment();
        return Task.CompletedTask;
    }
}

/// <summary>Dwa węzły klastra Quartz dzielące tę samą bazę; manualne wywołanie joba musi być obsłużone dokładnie raz.</summary>
public sealed class QuartzTests(PgFixture pg) : IClassFixture<PgFixture>, IAsyncLifetime
{
    private IHost _nodeA = null!;
    private IHost _nodeB = null!;

    public async ValueTask InitializeAsync()
    {
        await pg.ExecuteAsOwnerAsync("TRUNCATE outbox_messages, inbox_consumed;");
        QuartzJobCounter.Reset();

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:App"] = pg.AppConnectionString,
        }).Build();

        _nodeA = BuildNode(config);
        _nodeB = BuildNode(config);

        await _nodeA.StartAsync(TestContext.Current.CancellationToken);
        await _nodeB.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _nodeA.StopAsync(CancellationToken.None);
        await _nodeB.StopAsync(CancellationToken.None);
        _nodeA.Dispose();
        _nodeB.Dispose();
    }

    private static IHost BuildNode(IConfiguration config)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddConfiguration(config);
        builder.Logging.ClearProviders();

        var catalog = ModuleCatalog.Create(config, typeof(QuartzTests).Assembly);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddApplication(config, catalog);
        builder.Services.AddInfrastructure(config, catalog);
        return builder.Build();
    }

    [Fact]
    public async Task Recurring_job_runs_exactly_once_across_clustered_nodes()
    {
        var scheduler = await _nodeA.Services.GetRequiredService<ISchedulerFactory>().GetScheduler(TestContext.Current.CancellationToken);
        await scheduler.TriggerJob(new JobKey("ping-job"), TestContext.Current.CancellationToken);

        var attempts = 0;
        while (QuartzJobCounter.Runs == 0 && attempts++ < 100)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        // margines na ewentualne dodatkowe odpalenie w locie, zanim sprawdzimy, że się ustabilizowało
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        QuartzJobCounter.Runs.ShouldBe(1);
    }
}
