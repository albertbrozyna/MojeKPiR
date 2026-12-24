using MojeKpir.Application.Agent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Primitives;
using Scrutor;

namespace MojeKpir.Agent;

internal sealed class AgentPermissionProvider : IPermissionProvider
{
    public string Modul => "Agent";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("agent", "uzywaj", "Używanie agenta AI: rozmowa, zatwierdzanie planu, wykonanie kroków jako ten użytkownik, potwierdzenie lub odrzucenie zmian"),
    ];
}

internal sealed class AgentNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("agent", "Agent AI", "/agent", "smart_toy", "agent.uzywaj", 150, "Agent"),
    ];
}

public static class AgentDependencyInjection
{
    public static System.Reflection.Assembly Assembly => typeof(AgentDependencyInjection).Assembly;

    /// <summary>Rejestruje agenta; kompensatory (<see cref="IAgentCompensator"/>) są skanowane w assembly rdzenia i pluginów — nowy typ = nowa klasa.</summary>
    public static IServiceCollection AddAgentModule(this IServiceCollection services, IConfiguration configuration, IEnumerable<System.Reflection.Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Configure<AgentOptions>(configuration.GetSection(AgentOptions.Section));
        // Handlery, walidatory, joby i providery uprawnień/nawigacji dochodzą ze skanowania ModuleCatalog (assembly agenta jest w katalogu — Program.cs).
        services.Scan(scan => scan
            .FromAssemblies(assemblies)
            .AddClasses(c => c.AssignableTo<IAgentCompensator>(), publicOnly: false)
            .UsingRegistrationStrategy(RegistrationStrategy.Append)
            .As<IAgentCompensator>()
            .WithScopedLifetime());
        services.AddHttpClient<OllamaLlmClient>((sp, client) => client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<AgentOptions>>().Value.Ollama.TimeoutSeconds))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddHttpClient<AnthropicLlmClient>((sp, client) => client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<AgentOptions>>().Value.Anthropic.TimeoutSeconds))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.TryAddScoped<ILlmClient>(sp => sp.GetRequiredService<IOptions<AgentOptions>>().Value.Provider.ToUpperInvariant() switch
        {
            "OLLAMA" => sp.GetRequiredService<OllamaLlmClient>(),
            "ANTHROPIC" => sp.GetRequiredService<AnthropicLlmClient>(),
            _ => throw new InvalidOperationException("Agent:Provider musi mieć wartość Ollama albo Anthropic."),
        });
        services.TryAddScoped<AgentCallContext>();
        services.TryAddScoped<AgentSessionCodec>();
        services.TryAddScoped<AgentSessionAccess>();
        services.TryAddScoped<AgentPlanValidator>();
        services.TryAddScoped<AgentTurnRunner>();
        services.TryAddScoped<AgentExecutor>();
        services.TryAddScoped<IAgentService, AgentService>();
        services.TryAddSingleton<AgentRateLimiter>();
        services.TryAddScoped<AgentRetentionRunner>();
        return services;
    }
}

/// <summary>Retencja: usuwa nieaktywne sesje w stanach niewymagających decyzji. Sesje z niepotwierdzonymi zmianami nigdy nie są usuwane automatycznie.</summary>
internal sealed class AgentRetentionRunner(ISesjaAgentaRepository repo, TimeProvider time, IOptions<AgentOptions> options)
{
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        repo.RemoveExpiredAsync(time.GetUtcNow().AddDays(-Math.Max(1, options.Value.RetentionDays)), cancellationToken);
}

internal sealed partial class AgentRetentionJob(IServiceScopeFactory scopes, IOptions<AgentOptions> options, ILogger<AgentRetentionJob> logger) : IRecurringJob
{
    public string Name => "agent-retencja";

    public string CronExpression => options.Value.RetentionCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> tenantIds;
        using (var scope = scopes.CreateScope())
        {
            tenantIds = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var tenantId in tenantIds)
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new TenantId(tenantId), null);
            var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await sp.GetRequiredService<AgentRetentionRunner>().RunAsync(cancellationToken).ConfigureAwait(false);
                await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                LogFailed(ex, tenantId);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Retencja sesji agenta dla firmy {TenantId} zakończyła się błędem")]
    private partial void LogFailed(Exception ex, Guid tenantId);
}
