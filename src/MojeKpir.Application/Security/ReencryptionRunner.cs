using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Security.Jobs;

/// <summary>Ustawienia zadania kończącego rotację kluczy (sekcja <c>Keys:Przeszyfrowanie</c>).</summary>
public sealed class PrzeszyfrowanieOptions
{
    public const string Section = "Keys:Przeszyfrowanie";

    public string Cron { get; set; } = "0 3/10 * * * ?";

    public int Paczka { get; set; } = 200;
}

/// <summary>
/// Dokończenie rotacji kluczy: owija DEK bieżącym KEK, a po rotacji DEK wywołuje zarejestrowane <see cref="IReencryptable"/> aż do wyczerpania.
/// </summary>
public sealed partial class ReencryptionRunner(
    IEnumerable<IReencryptable> targets, ITenantContext tenantContext, ITenantRepository tenants, IDekRotation rotation, ILogger<ReencryptionRunner> logger)
{
    /// <summary>Przeszyfrowanie danych firmy (<c>null</c> = dane instancji pod kluczem systemowym).</summary>
    public async Task<int> RunAsync(TenantId? tenant, int batchSize, CancellationToken cancellationToken)
    {
        tenantContext.Set(tenant, null);
        var total = 0;
        foreach (var target in targets.Where(t => t.Systemowe == tenant is null))
        {
            int processed;
            do
            {
                processed = await target.ReencryptAsync(tenant ?? default, batchSize, cancellationToken).ConfigureAwait(false);
                total += processed;
            }
            while (processed >= batchSize);
        }

        return total;
    }

    /// <summary>
    /// Wszystkie firmy i instancja, które mają niedokończoną rotację. Błąd jednej firmy nie zatrzymuje pozostałych — następny przebieg spróbuje ponownie.
    /// Zwraca liczbę przeszyfrowanych wartości.
    /// </summary>
    public async Task<int> RunPendingAsync(int batchSize, CancellationToken cancellationToken)
    {
        tenantContext.Set(null, null);
        var total = 0;
        TenantId?[] wszystkie = [null, .. (await tenants.ListIdsAsync(cancellationToken).ConfigureAwait(false)).Select(id => (TenantId?)new TenantId(id))];
        foreach (var tenant in wszystkie)
        {
            try
            {
                if (!await rotation.RewrapAsync(tenant, cancellationToken).ConfigureAwait(false))
                {
                    continue;
                }

                var zmienione = await RunAsync(tenant, batchSize, cancellationToken).ConfigureAwait(false);
                total += zmienione;
                LogPrzeszyfrowano(tenant?.Value, zmienione);
                if (zmienione == 0)
                {
                    await rotation.CloseAsync(tenant, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogBlad(ex, tenant?.Value);
            }
        }

        return total;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Rotacja kluczy: przeszyfrowano {Liczba} wartości (firma {TenantId})")]
    private partial void LogPrzeszyfrowano(Guid? tenantId, int liczba);

    [LoggerMessage(Level = LogLevel.Error, Message = "Rotacja kluczy: nie udało się przeszyfrować danych (firma {TenantId}); kolejna próba w następnym przebiegu")]
    private partial void LogBlad(Exception ex, Guid? tenantId);
}

internal sealed class PrzeszyfrowanieJob(IServiceScopeFactory scopes, IOptions<PrzeszyfrowanieOptions> options) : IRecurringJob
{
    public string Name => "klucze-przeszyfrowanie";

    public string CronExpression => options.Value.Cron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ReencryptionRunner>().RunPendingAsync(options.Value.Paczka, cancellationToken).ConfigureAwait(false);
    }
}
