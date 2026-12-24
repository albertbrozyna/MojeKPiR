using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Ksef;

/// <summary>Stany i terminy faktur offline oraz alarmy. Nie łączy się z KSeF, więc działa także przy wyłączonej wysyłce — wtedy tym bardziej trzeba pilnować terminu.</summary>
internal sealed class PilnowanieOffline(
    ObslugaOffline obsluga, IUnitOfWork uow, ICzlonkostwoRepository czlonkowie, IRolaRepository role, INotificationService powiadomienia, ITranslator translator,
    DniWolneKatalog dniWolne, IBusinessCalendar kalendarz, TimeProvider time, IOptions<KsefOptions> options)
{
    public const string Typ = "ksef.offline";

    /// <summary>Jeden przebieg dla bieżącej firmy.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        await uow.BeginAsync(ct).ConfigureAwait(false);
        await PowiadomAsync(await obsluga.OdswiezWszystkieAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        await uow.CommitAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Po zmianie komunikatu: nowe terminy, a po końcu zdarzenia — od razu próba dosłania.</summary>
    public async Task PrzeliczAsync(KomunikatKsef zmieniony, CancellationToken ct)
    {
        foreach (var (_, w) in await obsluga.OdswiezWszystkieAsync(ct, zmieniony).ConfigureAwait(false))
        {
            if (zmieniony.Do is not null || zmieniony.Uniewazniony)
            {
                w.Przyspiesz(time.GetUtcNow());
            }
        }
    }

    /// <summary>Jedno powiadomienie na termin i etap (dzień przed, w dniu, po terminie), a nie na fakturę — podczas awarii może ich być wiele.</summary>
    private async Task PowiadomAsync(IReadOnlyList<(FakturaOffline Faktura, WysylkaKsef Wysylka)> faktury, CancellationToken ct)
    {
        var dzis = kalendarz.Today();
        var teraz = time.GetUtcNow();
        var alarmy = faktury.Select(x => x.Faktura)
            .Where(f => f.Termin is not null && f.Status is StatusFakturyOffline.Wystawiona or StatusFakturyOffline.Odrzucona or StatusFakturyOffline.Przeterminowana)
            .Where(f => f.Status != StatusFakturyOffline.Wystawiona || f.WystawionoO + options.Value.OfflineAlarmPo <= teraz)
            .Select(f => (Faktura: f, Termin: f.Termin!.Value, Etap: Etap(f.Termin!.Value, dzis)))
            .Where(x => x.Etap is not null).GroupBy(x => (x.Faktura.Srodowisko, x.Termin, x.Etap)).ToList();
        if (alarmy.Count == 0)
        {
            return;
        }

        var uprawnione = (await role.ListAsync(ct).ConfigureAwait(false)).Where(r => r.Uprawnienia.Contains("ksef.wysylka")).Select(r => r.Id.Value).ToHashSet();
        var adresaci = (await czlonkowie.ListAsync(ct).ConfigureAwait(false)).Where(c => c.JestAktywne && c.Role.Any(uprawnione.Contains)).ToList();
        foreach (var alarm in alarmy)
        {
            var (srodowisko, termin, etap) = alarm.Key;
            var numery = alarm.Select(x => x.Faktura.NumerFaktury).Order(StringComparer.Ordinal).ToList();
            var tresc = translator.T(
                "ksef.powiadomienie.offline_tresc",
                new Dictionary<string, object?>
                {
                    ["liczba"] = numery.Count, ["termin"] = translator.FormatDate(termin), ["srodowisko"] = translator.T($"ksef.srodowisko.{srodowisko}"),
                    ["numery"] = string.Join(", ", numery.Take(5)) + (numery.Count > 5 ? "…" : string.Empty),
                });
            foreach (var c in adresaci)
            {
                await powiadomienia.NotifyAsync(
                    new NotificationRequest(
                        c.UserId.Value, Typ, translator.T($"ksef.powiadomienie.offline_{etap}"), tresc,
                        $"ksef-offline:{etap}:{termin.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}:{srodowisko}", etap == "przed" ? PoziomPowiadomienia.Ostrzezenie : PoziomPowiadomienia.Pilne,
                        "/ksef/offline"),
                    ct).ConfigureAwait(false);
            }
        }
    }

    private string? Etap(DateOnly termin, DateOnly dzis) =>
        dzis > termin ? "po" : dzis == termin ? "w_dniu" : DzienRoboczy.Dodaj(dzis, 1, dniWolne.CzyWolny) >= termin ? "przed" : null;
}

/// <summary>Uruchamia <see cref="PilnowanieOffline"/> dla każdej firmy osobno; błąd jednej firmy nie zatrzymuje pozostałych.</summary>
public sealed partial class OfflineJobRunner(IServiceScopeFactory scopes, ILogger<OfflineJobRunner> logger)
{
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> firmy;
        using (var scope = scopes.CreateScope())
        {
            firmy = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var firma in firmy)
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(new TenantId(firma), null);
            try
            {
                await scope.ServiceProvider.GetRequiredService<PilnowanieOffline>().RunAsync(cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // izolacja firm: każdy błąd kończy tylko przebieg tej firmy
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                LogFirma(ex, firma);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Sprawdzenie terminów faktur offline dla firmy {TenantId} zakończyło się błędem")]
    private partial void LogFirma(Exception ex, Guid tenantId);
}

internal sealed class OfflineJob(IServiceScopeFactory scopes, IOptions<KsefOptions> options) : IRecurringJob
{
    public string Name => "ksef-offline";

    public string CronExpression => options.Value.OfflineCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<OfflineJobRunner>().RunOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Terminy dosłania faktur offline i koniec ważności certyfikatu w kalendarzu firmy.</summary>
internal sealed class ZrodloTerminowOffline(IKsefRepository ksef, IKsefOfflineRepository offline, IBusinessCalendar kalendarz, ITranslator translator) : IZrodloTerminowFirmy
{
    public string Kod => "ksef-offline";

    public string Nazwa => translator.T("ksef.terminy.nazwa");

    public string UprawnienieDoSzczegolow => "ksef.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var wynik = (await offline.TerminyAsync(od, @do, cancellationToken).ConfigureAwait(false)).Select(t => new TerminZrodla(
            $"doslanie:{t.Termin.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", translator.T("ksef.terminy.doslanie"), t.Termin,
            translator.T("ksef.terminy.doslanie_opis", new Dictionary<string, object?> { ["razem"] = t.Razem, ["nieprzeslane"] = t.Nieprzeslane }), "art. 106nda, 106nf i 106nh ustawy o VAT",
            t.Nieprzeslane == 0, null, "/ksef/offline")).ToList();
        if (await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false) is { } p
            && await offline.CertyfikatAsync(p.Srodowisko, cancellationToken).ConfigureAwait(false) is { Opis.WazneDo: { } koniec } c
            && kalendarz.ToBusinessDate(koniec) is var dzien && dzien >= od && dzien <= @do)
        {
            wynik.Add(new TerminZrodla($"certyfikat:{c.NumerSeryjny}", translator.T("ksef.terminy.certyfikat"), dzien, null, null, false, null, "/ksef/offline"));
        }

        return wynik;
    }
}

/// <summary>
/// Oznaczenie dowodu w JPK_VAT dla faktury offline, która nie ma jeszcze numeru KSeF (kod z reguły <c>ksef.offline</c>). Numer, gdy przyjdzie, zastępuje oznaczenie. Wyboru użytkownika
/// i zatwierdzonego rozliczenia nie zmieniamy.
/// </summary>
internal sealed class OznaczenieOfflineWVatHandler(ITenantContext tenant, IVatRepository vat, IRuleSetResolver reguly) : IEventHandler<FakturaWystawionaOffline>
{
    public async Task Handle(FakturaWystawionaOffline domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent.Srodowisko != nameof(SrodowiskoKsef.Produkcja))
        {
            return;
        }

        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if ((await reguly.ForAsync(domainEvent.DataWystawienia, cancellationToken).ConfigureAwait(false)).Get(KsefRuleKeys.Offline) is not { IsSuccess: true, Value: var regula })
        {
            return;
        }

        var dowod = regula.Dla(Enum.Parse<TrybOfflineKsef>(domainEvent.Tryb)).DowodJpk;
        foreach (var z in await vat.ZapisyDokumentuAsync(domainEvent.FakturaId, cancellationToken).ConfigureAwait(false))
        {
            if (z is { Rejestr: RejestrVat.Sprzedaz, RozliczenieId: null, Rodzaj: RodzajZapisuVat.Dokument, NumerKsef: null, Oznaczenia.Dowod: null })
            {
                z.Oznacz(z.Oznaczenia with { Dowod = dowod });
            }
        }
    }
}
