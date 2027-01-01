using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Tenancy;

public sealed class IdempotencjaOptions
{
    public const string Section = "Idempotencja";

    /// <summary>Po tylu dniach klucz żądania i zapisana odpowiedź są usuwane; to samo żądanie wykona się wtedy od nowa. 0 wyłącza sprzątanie.</summary>
    public int RetencjaDni { get; set; } = 7;
}

/// <summary>Usuwa stare klucze idempotencji razem z zapisanymi odpowiedziami (zawierają dane firmy). Każda firma osobno, bo tabelę chroni RLS.</summary>
internal sealed partial class RetencjaIdempotencjiJob(
    IServiceScopeFactory scopes, IOptions<IdempotencjaOptions> options, TimeProvider time, ILogger<RetencjaIdempotencjiJob> logger) : IRecurringJob
{
    public string Name => "idempotencja-retencja";

    public string CronExpression => "0 50 2 * * ?";

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        if (options.Value.RetencjaDni <= 0)
        {
            return;
        }

        IReadOnlyList<Guid> firmy;
        using (var scope = scopes.CreateScope())
        {
            firmy = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        var granica = time.GetUtcNow().AddDays(-options.Value.RetencjaDni);
        var razem = 0;
        foreach (var firma in firmy)
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(new TenantId(firma), null);
            razem += await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<IdempotencyRecord>().Where(r => r.CreatedAt < granica)
                .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }

        if (razem > 0)
        {
            LogUsuniete(razem, options.Value.RetencjaDni);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Usunięto {Liczba} kluczy idempotencji starszych niż {Dni} dni")]
    private partial void LogUsuniete(int liczba, int dni);
}
