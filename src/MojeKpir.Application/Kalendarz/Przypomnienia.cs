using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Kalendarz;

/// <summary>
/// Materializuje przypomnienia o nadchodzących terminach bieżącej firmy w skrzynkach adresatów. Idempotentne: klucz deduplikacji
/// (termin, data, próg) sprawia, że powtórne uruchomienia nie tworzą duplikatów. Przy opóźnieniu wysyłany jest tylko najbliższy aktualny próg.
/// </summary>
internal sealed class PrzypomnieniaFirmyRunner(
    KalendarzZbieracz zbieracz, INotificationService powiadomienia, ICzlonkostwoRepository czlonkowie, IBusinessCalendar kalendarz, IOptions<KalendarzOptions> options)
{
    public const string TypWlasny = "kalendarz.termin-wlasny";
    public const string TypZrodla = "kalendarz.termin-zrodla";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var aktywni = (await czlonkowie.ListAsync(cancellationToken).ConfigureAwait(false)).Where(c => c.JestAktywne).Select(c => c.UserId.Value).ToList();
        var utworzone = 0;
        var zrodlaDni = options.Value.PrzypomnieniaZrodelDni;
        foreach (var w in await zbieracz.ZbierzAsync(dzis, dzis.AddDays(ReguliKalendarza.MaksDniWczesniej), dzis.AddDays(zrodlaDni.DefaultIfEmpty(0).Max()), cancellationToken).ConfigureAwait(false))
        {
            if (w.Wpis.Wykonany)
            {
                continue;
            }

            var wlasny = w.Wpis.TerminId is not null;
            var progi = w.Dni ?? zrodlaDni;
            var zostalo = w.Wpis.Data.DayNumber - dzis.DayNumber;
            var prog = progi.Where(d => d >= zostalo).DefaultIfEmpty(-1).Min();
            if (prog < 0)
            {
                continue;
            }

            var adresaci = w.Adresat is { } a ? aktywni.Where(u => u == a) : aktywni;
            var klucz = $"kal:{w.Wpis.TerminId?.ToString("N") ?? w.Wpis.Zrodlo + ":" + w.Wpis.Klucz}:{w.Wpis.Data:yyyyMMdd}:{prog}";
            foreach (var userId in adresaci)
            {
                var niezweryfikowany = w.Wpis.Status == nameof(StatusZrodlaTerminow.Niezweryfikowane);
                var request = new NotificationRequest(
                    userId, wlasny ? TypWlasny : TypZrodla, Tytul(w.Wpis.Tytul, zostalo),
                    $"{w.Wpis.Data:yyyy-MM-dd} — {w.Wpis.Tytul}{(niezweryfikowany ? " (źródło niezweryfikowane)" : string.Empty)}",
                    klucz[..Math.Min(klucz.Length, ReguliPowiadomien.MaksKlucz)], Poziom(zostalo), w.Wpis.Link ?? "/kalendarz");
                var wynik = await powiadomienia.NotifyAsync(request, cancellationToken).ConfigureAwait(false);
                if (wynik.IsSuccess && wynik.Value)
                {
                    utworzone++;
                }
            }
        }

        return utworzone;
    }

    private static string Tytul(string tytul, int zostalo)
    {
        var t = zostalo switch { 0 => "Termin dziś", 1 => "Termin jutro", _ => $"Termin za {zostalo} dni" };
        var wynik = $"{t}: {tytul}";
        return wynik.Length > ReguliPowiadomien.MaksTytul ? wynik[..ReguliPowiadomien.MaksTytul] : wynik;
    }

    private static PoziomPowiadomienia Poziom(int zostalo) => zostalo switch
    {
        <= 0 => PoziomPowiadomienia.Pilne,
        <= 3 => PoziomPowiadomienia.Ostrzezenie,
        _ => PoziomPowiadomienia.Info,
    };
}

/// <summary>Wysyła zestawienia e-mail (użytkownicy w trybie <see cref="TrybPowiadomienPocztowych.Zestawienie"/> z włączonym kanałem e-mail) i porządkuje skrzynki.</summary>
internal sealed class ZestawieniaFirmyRunner(
    IPreferencjePowiadomienRepository preferencje, IPowiadomienieRepository powiadomienia, ICzlonkostwoRepository czlonkowie, IIdentityGateway identity, IEventPublisher publisher,
    TimeProvider time, IOptions<KalendarzOptions> options)
{
    private const int MaksPozycji = 50;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var wyslane = 0;
        foreach (var p in await preferencje.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (p.Tryb != TrybPowiadomienPocztowych.Zestawienie || !p.Kanaly.Contains(ReguliPowiadomien.KanalEmail, StringComparer.Ordinal))
            {
                continue;
            }

            var pozycje = await powiadomienia.ListUnsentEmailAsync(p.UserId, MaksPozycji, cancellationToken).ConfigureAwait(false);
            if (pozycje.Count == 0 || await identity.GetAccountAsync(new UserId(p.UserId), cancellationToken).ConfigureAwait(false) is not { } konto)
            {
                continue;
            }

            publisher.Publish(new ZazadanoWyslaniaEmaila(konto.Email, PowiadomieniaEmailSzablony.Zestawienie, null, PowiadomieniaEmailSzablony.ZlozZestawienie(pozycje)));
            var teraz = time.GetUtcNow();
            foreach (var n in pozycje)
            {
                n.OznaczWyslanoEmail(teraz);
            }

            wyslane++;
        }

        foreach (var c in (await czlonkowie.ListAsync(cancellationToken).ConfigureAwait(false)).Where(c => c.JestAktywne))
        {
            await powiadomienia.TrimReadAsync(c.UserId.Value, options.Value.MaksPowiadomienNaUzytkownika, cancellationToken).ConfigureAwait(false);
        }

        return wyslane;
    }
}

/// <summary>Uruchamia runner w kontekście każdej firmy osobno (zakres DI, tenant, transakcja); błąd jednej firmy nie zatrzymuje pozostałych.</summary>
public sealed partial class KalendarzJobRunner(IServiceScopeFactory scopes, ILogger<KalendarzJobRunner> logger)
{
    public Task<int> RunRemindersOnceAsync(CancellationToken cancellationToken) => RunAsync<PrzypomnieniaFirmyRunner>(r => r.RunAsync(cancellationToken), cancellationToken);

    public Task<int> RunDigestOnceAsync(CancellationToken cancellationToken) => RunAsync<ZestawieniaFirmyRunner>(r => r.RunAsync(cancellationToken), cancellationToken);

    private async Task<int> RunAsync<TRunner>(Func<TRunner, Task<int>> run, CancellationToken cancellationToken)
        where TRunner : notnull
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
                total += await run(sp.GetRequiredService<TRunner>()).ConfigureAwait(false);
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

    [LoggerMessage(Level = LogLevel.Error, Message = "Job kalendarza dla firmy {TenantId} zakończył się błędem")]
    private partial void LogTenantFailed(Exception ex, Guid tenantId);
}

internal sealed class KalendarzPrzypomnieniaJob(IServiceScopeFactory scopes, IOptions<KalendarzOptions> options) : IRecurringJob
{
    public string Name => "kalendarz-przypomnienia";

    public string CronExpression => options.Value.PrzypomnieniaCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<KalendarzJobRunner>().RunRemindersOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class PowiadomieniaZestawienieJob(IServiceScopeFactory scopes, IOptions<KalendarzOptions> options) : IRecurringJob
{
    public string Name => "powiadomienia-zestawienie";

    public string CronExpression => options.Value.ZestawienieCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<KalendarzJobRunner>().RunDigestOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}
