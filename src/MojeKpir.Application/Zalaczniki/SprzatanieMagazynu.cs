using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Zalaczniki;

/// <summary>Wynik przebiegu: <paramref name="Osierocone"/> znalezione po karencji, <paramref name="Usuniete"/> skasowane (0 w trybie raportu).</summary>
public sealed record WynikSprzatania(int Osierocone, long Bajty, int Usuniete, int NieznaneFirmy);

/// <summary>
/// Pliki w magazynie, na które nie wskazuje żadna wersja załącznika (pozostałość po wycofanej transakcji). To sprzątanie techniczne: załączniki
/// „w koszu” i po retencji nadal mają wersje, więc nie są osierocone. Domyślnie tylko raport; kasowanie włącza operator (<see cref="SprzatanieOptions.Kasuj"/>).
/// </summary>
public sealed partial class SprzatanieMagazynu(
    IServiceScopeFactory scopes, IFileStorage storage, IOptions<ZalacznikiOptions> options, TimeProvider time, ILogger<SprzatanieMagazynu> logger)
{
    public async Task<WynikSprzatania> RunOnceAsync(CancellationToken cancellationToken)
    {
        var opcje = options.Value.Sprzatanie;
        var granica = time.GetUtcNow() - TimeSpan.FromDays(Math.Max(1, opcje.KarencjaDni));
        var razem = new WynikSprzatania(0, 0, 0, 0);

        HashSet<Guid> znane;
        using (var scope = scopes.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(null, null);
            znane = [.. await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false)];
        }

        foreach (var firma in await storage.ListTenantsAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!znane.Contains(firma.Value))
            {
                // Pliki firmy, której nie ma w bazie: usunięta firma albo program podłączony do niewłaściwej bazy — nigdy nie kasujemy sami.
                razem = razem with { NieznaneFirmy = razem.NieznaneFirmy + 1 };
                LogNieznana(firma.Value);
                continue;
            }

            var (liczba, bajty, usuniete) = await FirmaAsync(firma, granica, opcje, cancellationToken).ConfigureAwait(false);
            razem = razem with { Osierocone = razem.Osierocone + liczba, Bajty = razem.Bajty + bajty, Usuniete = razem.Usuniete + usuniete };
        }

        var tymczasowe = await storage.CleanTemporaryAsync(granica, opcje.Kasuj, cancellationToken).ConfigureAwait(false);
        LogKoniec(razem.Osierocone, razem.Bajty, razem.Usuniete, tymczasowe, opcje.Kasuj ? "kasowanie" : "raport");
        return razem;
    }

    private async Task<(int Liczba, long Bajty, int Usuniete)> FirmaAsync(TenantId firma, DateTimeOffset granica, SprzatanieOptions opcje, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(firma, null);
        var uzywane = (await sp.GetRequiredService<ITenantLifecycleStore>().ListFileKeysAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);

        var sieroty = new List<ObiektMagazynu>();
        await foreach (var obiekt in storage.ListAsync(firma, cancellationToken).ConfigureAwait(false))
        {
            if (obiekt.Zapisano < granica && !uzywane.Contains(obiekt.Klucz.Name))
            {
                sieroty.Add(obiekt);
            }
        }

        if (sieroty.Count == 0)
        {
            return default;
        }

        var bajty = sieroty.Sum(o => o.Rozmiar);
        LogFirma(firma.Value, sieroty.Count, bajty);
        if (!opcje.Kasuj)
        {
            return (sieroty.Count, bajty, 0);
        }

        if (sieroty.Count > opcje.BezpiecznikNaFirme)
        {
            LogBezpiecznik(firma.Value, sieroty.Count, opcje.BezpiecznikNaFirme);
            return (sieroty.Count, bajty, 0);
        }

        var uow = sp.GetRequiredService<IUnitOfWork>();
        var zalaczniki = sp.GetRequiredService<IZalacznikRepository>();
        var usuniete = 0;
        foreach (var obiekt in sieroty)
        {
            // Ta sama blokada co przy zapisie treści: równoległy upload tego pliku albo już ma wersję, albo zapisze obiekt po nas od nowa.
            await uow.BeginAsync(cancellationToken).ConfigureAwait(false);
            await zalaczniki.LockContentAsync(obiekt.Klucz.Name, cancellationToken).ConfigureAwait(false);
            if (await zalaczniki.FindVersionBySha256Async(obiekt.Klucz.Name, cancellationToken).ConfigureAwait(false) is null)
            {
                await storage.DeleteAsync(obiekt.Klucz, cancellationToken).ConfigureAwait(false);
                usuniete++;
            }

            await uow.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        await sp.GetRequiredService<IAuditLog>().AppendIndependentAsync(
            new AuditRecord(AuditActorType.System, null, "zalaczniki.sprzatanie", "osierocone-pliki", usuniete.ToString(CultureInfo.InvariantCulture), AuditOutcome.Success, null, null, null),
            firma, null, cancellationToken).ConfigureAwait(false);
        return (sieroty.Count, bajty, usuniete);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Osierocone pliki załączników firmy {TenantId}: {Liczba}, {Bajty} B")]
    private partial void LogFirma(Guid tenantId, int liczba, long bajty);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Magazyn załączników zawiera pliki firmy {TenantId}, której nie ma w bazie — sprawdź ręcznie, program ich nie usunie")]
    private partial void LogNieznana(Guid tenantId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Nie usunięto osieroconych plików firmy {TenantId}: jest ich {Liczba}, a bezpiecznik dopuszcza {Limit}. Sprawdź, czy baza i magazyn pochodzą z tej samej chwili")]
    private partial void LogBezpiecznik(Guid tenantId, int liczba, int limit);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sprzątanie magazynu załączników ({Tryb}): osierocone {Osierocone} ({Bajty} B), usunięte {Usuniete}, niedokończone zapisy {Tymczasowe}")]
    private partial void LogKoniec(int osierocone, long bajty, int usuniete, int tymczasowe, string tryb);
}

internal sealed class SprzatanieMagazynuJob(SprzatanieMagazynu sprzatanie, IOptions<ZalacznikiOptions> options) : IRecurringJob
{
    public string Name => "zalaczniki-sprzatanie";

    public string CronExpression => options.Value.Sprzatanie.Cron;

    public Task ExecuteAsync(CancellationToken cancellationToken) => sprzatanie.RunOnceAsync(cancellationToken);
}
