using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Jobs;
using Quartz;

namespace MojeKpir.Infrastructure.Jobs;

internal static class QuartzSetup
{
    public static IServiceCollection AddQuartzWithPersistentStore(this IServiceCollection services, IConfiguration configuration, IReadOnlyList<IRecurringJob> jobs)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(jobs);

        services.AddQuartz(quartz =>
        {
            quartz.UsePersistentStore(store =>
            {
                store.UseDataSource(ds =>
                {
                    // Odczyt leniwy (jak w AppDbContext), żeby testy mogły podmienić ConnectionStrings:App po AddInfrastructure.
                    ds.Provider = "Npgsql";
                    ds.ConnectionString = Environment.GetEnvironmentVariable("MOJEKPIR_MIGRATIONS_CONNECTION")
                        ?? configuration.GetConnectionString("App")
                        ?? throw new InvalidOperationException("Brak ConnectionStrings:App ani MOJEKPIR_MIGRATIONS_CONNECTION dla Quartz.");
                });
                store.UseDriverDelegate<Quartz.Impl.AdoJobStore.PostgreSQLDelegate>();
                store.UseSerializer<Quartz.Impl.SystemTextJsonObjectSerializer>();
                store.UseClustering();
            });

            foreach (var job in jobs)
            {
                var jobKey = new JobKey(job.Name);
                quartz.AddJob<RecurringJobAdapter>(builder => builder
                    .WithIdentity(jobKey)
                    .StoreDurably()
                    .UsingJobData(RecurringJobAdapter.JobNameKey, job.Name));
                quartz.AddTrigger<RecurringJobAdapter>(trigger => trigger
                    .ForJob(jobKey)
                    .WithIdentity(job.Name + "-trigger")
                    .WithCronSchedule(job.CronExpression));
            }
        });

        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);
        return services;
    }
}
