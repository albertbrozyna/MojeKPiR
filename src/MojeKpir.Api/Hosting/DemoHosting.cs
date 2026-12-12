using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using MojeKpir.Application.Demo;

namespace MojeKpir.Api.Hosting;

internal sealed class DemoEnvironment(IHostEnvironment environment) : IDemoEnvironment
{
    public bool IsProduction => environment.IsProduction();
}

internal static class DemoOutput
{
    /// <summary>Wypisuje wynik na standardowe wyjście (nie do logów); hasło jednorazowe pojawia się tylko tutaj, tylko przy utworzeniu.</summary>
    public static void Print(DemoSeedResult result)
    {
        Console.Out.WriteLine($"[demo] {result.Status}: {result.Message}");
        if (result is { Status: DemoSeedStatus.Created, OwnerPassword: not null })
        {
            Console.Out.WriteLine($"[demo] Konto demo (jednorazowe, dane fikcyjne): {result.OwnerEmail} / {result.OwnerPassword}");
            Console.Out.WriteLine("[demo] Hasło nie zostanie wyświetlone ponownie. To konto służy wyłącznie do demonstracji.");
        }
    }
}

/// <summary>Polecenie <c>seed-demo</c>: uruchamia hosta na losowym porcie pętli zwrotnej, wgrywa dane demo przez publiczne API i kończy.</summary>
internal static class DemoCommand
{
    public static async Task<int> RunAsync(WebApplication app)
    {
        await app.StartAsync().ConfigureAwait(false);
        try
        {
            var result = await SeedAsync(app.Services, CancellationToken.None).ConfigureAwait(false);
            DemoOutput.Print(result);
            return result.Status is DemoSeedStatus.Created or DemoSeedStatus.AlreadySeeded ? 0 : 1;
        }
        finally
        {
            await app.StopAsync().ConfigureAwait(false);
        }
    }

    public static async Task<DemoSeedResult> SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var address = services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault()
            ?? throw new InvalidOperationException("Serwer nie udostępnił adresu nasłuchu.");
        using var scope = services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<DemoSeeder>();
        return await seeder.RunAsync(() => new HttpClient { BaseAddress = new Uri(address.Replace("[::]", "127.0.0.1", StringComparison.Ordinal).Replace("0.0.0.0", "127.0.0.1", StringComparison.Ordinal)) }, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Przy <c>Demo:Enabled=true</c> wgrywa dane demo po starcie (idempotentnie; odmowa w produkcji i przy danych rzeczywistych jest logowana).</summary>
internal sealed class DemoStartupService(IServiceProvider services, IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource();
        await using var registration = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await started.Task.WaitAsync(stoppingToken).ConfigureAwait(false);
        try
        {
            var result = await DemoCommand.SeedAsync(services, stoppingToken).ConfigureAwait(false);
            DemoOutput.Print(result);
        }
        catch (OperationCanceledException)
        {
        }
    }
}

internal static class DemoHostingExtensions
{
    public static IServiceCollection AddDemoHosting(this IServiceCollection services, IConfiguration configuration, bool runAtStartup)
    {
        services.AddSingleton<IDemoEnvironment, DemoEnvironment>();
        services.AddSingleton<IDemoApiFactory, DemoApiFactory>();
        if (runAtStartup && configuration.GetSection(DemoOptions.Section).Get<DemoOptions>()?.Enabled == true)
        {
            services.AddHostedService<DemoStartupService>();
        }

        return services;
    }
}
