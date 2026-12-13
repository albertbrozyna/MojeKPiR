using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Domain.KursyWalut;

namespace MojeKpir.Application.KursyWalut;

/// <summary>Pobiera z wyprzedzeniem ostatnie kursy skonfigurowanych walut do cache (dane globalne, bez kontekstu tenanta).</summary>
public sealed partial class KursyWalutPrefetcher(IExchangeRateSource source, IExchangeRateStore store, TimeProvider time, IOptions<KursyWalutOptions> options, ILogger<KursyWalutPrefetcher> logger)
{
    /// <summary>Pobiera serie dla skonfigurowanych walut i zapisuje je w cache.</summary>
    /// <returns>Liczba par (waluta, tabela), dla których pobranie się powiodło.</returns>
    public async Task<int> PobierzAsync(CancellationToken cancellationToken)
    {
        var ustawienia = options.Value;
        var teraz = time.GetUtcNow();
        var dzis = DateOnly.FromDateTime(teraz.UtcDateTime);
        var od = dzis.AddDays(-Math.Max(1, ustawienia.PrefetchDniWstecz));
        var powodzenia = 0;
        var pary = ustawienia.PrefetchWalutyA.Select(w => (Waluta: w, Tabela: TabelaKursow.A))
            .Concat(ustawienia.PrefetchWalutyB.Select(w => (Waluta: w, Tabela: TabelaKursow.B)));
        foreach (var (waluta, tabela) in pary)
        {
            var kod = waluta.Trim().ToUpperInvariant();
            var seria = await source.PobierzSerieAsync(kod, tabela, od, dzis, cancellationToken).ConfigureAwait(false);
            if (seria.IsFailure)
            {
                LogBlad(kod, tabela.ToString(), seria.Error.Code);
                continue;
            }

            // Pokrycie do wczoraj: kurs dnia bieżącego mógł jeszcze nie zostać opublikowany.
            await store.SaveAsync([.. seria.Value], source.Nazwa, (kod, tabela, od, dzis.AddDays(-1)), teraz, cancellationToken).ConfigureAwait(false);
            powodzenia++;
        }

        return powodzenia;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Prefetch kursów {Waluta} (tabela {Tabela}) nie powiódł się: {Kod}")]
    private partial void LogBlad(string waluta, string tabela, string kod);
}

internal sealed class KursyWalutPrefetchJob(IServiceScopeFactory scopes, IOptions<KursyWalutOptions> options) : IRecurringJob
{
    public string Name => "kursy-walut-prefetch";

    public string CronExpression => options.Value.PrefetchCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<KursyWalutPrefetcher>().PobierzAsync(cancellationToken).ConfigureAwait(false);
    }
}
