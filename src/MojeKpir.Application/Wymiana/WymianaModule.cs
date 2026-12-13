using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Primitives;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Persistence;

namespace MojeKpir.Application.Wymiana;

public static class WymianaDependencyInjection
{
    /// <summary>
    /// Rejestracja modułu wymiany danych (z <c>AddApplication</c>): formaty (<see cref="IDataExchangeFormat"/>) i encje (<see cref="IExchangeEntity"/>) ze skanu
    /// wszystkich assembly (rdzeń + pluginy) — nowy format/encja = nowa klasa, bez edycji istniejących plików (ADR-061).
    /// </summary>
    internal static IServiceCollection AddWymianaApplication(this IServiceCollection services, IConfiguration configuration, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Configure<WymianaOptions>(configuration.GetSection(WymianaOptions.Section));
        services.Scan(scan => scan
            .FromAssemblies(assemblies)
            .AddClasses(c => c.AssignableToAny(typeof(IDataExchangeFormat), typeof(IExchangeEntity)), publicOnly: false)
            .UsingRegistrationStrategy(Scrutor.RegistrationStrategy.Append)
            .As(t => t.GetInterfaces().Where(i => i == typeof(IDataExchangeFormat) || i == typeof(IExchangeEntity)))
            .WithScopedLifetime());
        services.AddScoped<RejestrEncjiWymiany>();
        services.AddScoped<RejestrFormatowWymiany>();
        services.AddScoped<ImportAnalyzer>();
        services.AddScoped<ZadaniaEksportuFirmyRunner>();
        services.AddSingleton<WymianaJobRunner>();
        return services;
    }
}

/// <summary>Uruchamia zadania eksportu w kontekście każdej firmy osobno (zakres DI, tenant, transakcja); błąd jednej firmy nie zatrzymuje pozostałych.</summary>
public sealed partial class WymianaJobRunner(IServiceScopeFactory scopes, ILogger<WymianaJobRunner> logger)
{
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> tenantIds;
        using (var scope = scopes.CreateScope())
        {
            tenantIds = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        var total = 0;
        foreach (var tenantId in tenantIds)
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new TenantId(tenantId), null);
            var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                total += await sp.GetRequiredService<ZadaniaEksportuFirmyRunner>().RunAsync(cancellationToken).ConfigureAwait(false);
                await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                LogTenantFailed(ex, tenantId);
            }
        }

        return total;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Job wymiany danych dla firmy {TenantId} zakończył się błędem")]
    private partial void LogTenantFailed(Exception ex, Guid tenantId);
}

/// <summary>Job cykliczny kolejki zadań eksportu (Quartz, klaster: <c>DisallowConcurrentExecution</c>).</summary>
internal sealed class PrzetwarzanieEksportuWymianyJob(IServiceScopeFactory scopes, IOptions<WymianaOptions> options) : IRecurringJob
{
    public string Name => "wymiana-eksport-kolejka";

    public string CronExpression => options.Value.KolejkaCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<WymianaJobRunner>().RunOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class WymianaPermissionProvider : IPermissionProvider
{
    public string Modul => "Wymiana";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("wymiana", "odczyt", "Katalog wymiany danych, profile mapowań i historia importów"),
        new("wymiana", "import", "Import danych z plików (CSV/JSON/XLSX), zarządzanie profilami mapowań"),
        new("wymiana", "eksport", "Eksport danych do plików (CSV/JSON/XLSX), także zadaniami asynchronicznymi", PermissionTags.DlaAudytora),
    ];
}

internal sealed class WymianaNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("wymiana", "Wymiana danych", "/wymiana", "swap_horiz", "wymiana.odczyt", 18, "Dane"),
    ];
}
