using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.ZdrowieKsiegi;

/// <summary>Opcje (sekcja <c>ZdrowieKsiegi</c>).</summary>
public sealed class ZdrowieKsiegiOptions
{
    public const string Section = "ZdrowieKsiegi";

    /// <summary>Cron sprawdzenia poprzedniego miesiąca (czas UTC) — domyślnie w poniedziałki rano.</summary>
    public string Cron { get; set; } = "0 40 4 ? * MON";
}

/// <summary>
/// Sprawdza poprzedni miesiąc bieżącej firmy i powiadamia osoby z uprawnieniem. Każdy dostaje tylko liczby z kontroli, które sam może otworzyć, i tylko wtedy, gdy coś się zmieniło
/// od ostatniego powiadomienia (skrót zestawu spraw jest częścią klucza).
/// </summary>
internal sealed class PowiadomieniaZdrowia(
    SprawdzanieKsiag sprawdzanie, ICzlonkostwoRepository czlonkowie, IRolaRepository role, INotificationService powiadomienia, IBusinessCalendar kalendarz, ITranslator translator)
{
    public const string Typ = "zdrowie-ksiegi";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var uprawnieniaRol = (await role.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.Id.Value, r => r.Uprawnienia);
        var osoby = (await czlonkowie.ListAsync(cancellationToken).ConfigureAwait(false)).Where(c => c.JestAktywne)
            .Select(c => (Id: c.UserId.Value, Uprawnienia: c.Role.SelectMany(r => uprawnieniaRol.GetValueOrDefault(r) ?? []).ToHashSet(StringComparer.Ordinal)))
            .Where(o => o.Uprawnienia.Contains(SprawdzanieKsiag.Uprawnienie)).ToList();
        if (osoby.Count == 0)
        {
            return 0;
        }

        var okres = OkresPodatkowy.Dla(kalendarz.Today(), RodzajOkresu.Miesiac).Poprzedni();
        var wyslane = 0;
        foreach (var grupa in osoby.GroupBy(o => string.Join(',', o.Uprawnienia.Order(StringComparer.Ordinal)), StringComparer.Ordinal))
        {
            var kontrole = await sprawdzanie.SprawdzAsync(okres, null, grupa.First().Uprawnienia.Contains, cancellationToken).ConfigureAwait(false);
            var (bledy, ostrzezenia) = (kontrole.Sum(k => k.Bledy), kontrole.Sum(k => k.Ostrzezenia));
            if (bledy + ostrzezenia == 0)
            {
                continue;
            }

            var skrot = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(
                '\n', kontrole.SelectMany(k => (k.Wynik?.Ustalenia ?? []).Select(u => $"{k.Kontrola.Kod}:{u.Klucz}:{u.Poziom}")).Order(StringComparer.Ordinal)))))[..16];
            foreach (var o in grupa)
            {
                var wynik = await powiadomienia.NotifyAsync(
                    new NotificationRequest(
                        o.Id, Typ, translator.T("zdrowie.powiadomienie.tytul", okres.ToString()), translator.T("zdrowie.powiadomienie.tresc", bledy, ostrzezenia), $"zdrowie:{okres}:{skrot}",
                        bledy > 0 ? PoziomPowiadomienia.Ostrzezenie : PoziomPowiadomienia.Info, $"/zdrowie-ksiegi?okres={okres}"),
                    cancellationToken).ConfigureAwait(false);
                wyslane += wynik is { IsSuccess: true, Value: true } ? 1 : 0;
            }
        }

        return wyslane;
    }
}

/// <summary>Sprawdza każdą firmę w osobnym zakresie i transakcji; błąd jednej nie zatrzymuje pozostałych.</summary>
public sealed partial class ZdrowieKsiegiJobRunner(IServiceScopeFactory scopes, ILogger<ZdrowieKsiegiJobRunner> logger)
{
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> firmy;
        using (var scope = scopes.CreateScope())
        {
            firmy = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        var razem = 0;
        foreach (var firma in firmy)
        {
            await using var scope = scopes.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new TenantId(firma), null);
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                razem += await sp.GetRequiredService<PowiadomieniaZdrowia>().RunAsync(cancellationToken).ConfigureAwait(false);
                await uow.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await uow.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                LogFirma(ex, firma);
            }
        }

        return razem;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Kontrola ksiąg firmy {TenantId} zakończyła się błędem")]
    private partial void LogFirma(Exception ex, Guid tenantId);
}

internal sealed class ZdrowieKsiegiJob(ZdrowieKsiegiJobRunner runner, IOptions<ZdrowieKsiegiOptions> options) : IRecurringJob
{
    public string Name => "zdrowie-ksiegi";

    public string CronExpression => options.Value.Cron;

    public Task ExecuteAsync(CancellationToken cancellationToken) => runner.RunOnceAsync(cancellationToken);
}
