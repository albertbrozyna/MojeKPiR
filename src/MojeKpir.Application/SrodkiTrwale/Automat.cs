using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.SrodkiTrwale;

/// <summary>Opcje (sekcja <c>AmortyzacjaAutomat</c>).</summary>
public sealed class AmortyzacjaAutomatOptions
{
    public const string Section = "AmortyzacjaAutomat";

    /// <summary>Codziennie rano (UTC): powtórka jest bezpieczna, bo odpis za miesiąc powstaje raz, a środek dodany z opóźnieniem dostanie odpis następnego dnia.</summary>
    public string Cron { get; set; } = "0 20 4 * * ?";
}

public interface IAutomatAmortyzacjiRepository
{
    void Add(AutomatAmortyzacji automat);

    Task<AutomatAmortyzacji?> GetAsync(CancellationToken cancellationToken);
}

public sealed record AutomatAmortyzacjiDto(bool Wlaczony, DateTimeOffset? ZmienionoO);

public sealed record AutomatAmortyzacjiDane(bool Wlaczony);

[RequiresPermission("srodki-trwale.odczyt")]
public sealed record PobierzAutomatAmortyzacji : IQuery<AutomatAmortyzacjiDto>, ITenantScoped;

/// <summary>Automat zapisuje koszty w księdze (bufor) bez pytania, więc włącza go tylko człowiek — nie klucz API.</summary>
[RequiresPermission("srodki-trwale.amortyzacja")]
public sealed record UstawAutomatAmortyzacji(bool Wlaczony) : ICommand<AutomatAmortyzacjiDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "amortyzacja-automat";

    string IAuditSubject.ResourceId => "firma";
}

internal sealed class AutomatAmortyzacjiHandler(IAutomatAmortyzacjiRepository automaty, ITenantContext tenant, ICurrentUser uzytkownik, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<PobierzAutomatAmortyzacji, Result<AutomatAmortyzacjiDto>>, IRequestHandler<UstawAutomatAmortyzacji, Result<AutomatAmortyzacjiDto>>
{
    public async Task<Result<AutomatAmortyzacjiDto>> Handle(PobierzAutomatAmortyzacji request, CancellationToken cancellationToken) =>
        Dto(await automaty.GetAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<AutomatAmortyzacjiDto>> Handle(UstawAutomatAmortyzacji request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var istniejacy = await automaty.GetAsync(cancellationToken).ConfigureAwait(false);
        var a = istniejacy ?? AutomatAmortyzacji.Utworz(new AutomatAmortyzacjiId(ids.NewId()), tenantId);
        a.Ustaw(request.Wlaczony, uzytkownik.UserId?.Value, time.GetUtcNow());
        if (istniejacy is null)
        {
            automaty.Add(a);
        }

        return Dto(a);
    }

    private static AutomatAmortyzacjiDto Dto(AutomatAmortyzacji? a) => new(a?.Wlaczony == true, a?.ZmienionoO);
}

/// <summary>
/// Nalicza odpisy za poprzedni miesiąc bieżącej firmy tą samą operacją co człowiek i powiadamia osoby, które mogą je naliczać. Nie rusza miesiąca, w którym nie ma nic nowego,
/// dlatego zapis świadomie usunięty z bufora nie wraca następnego dnia.
/// </summary>
internal sealed class NaliczanieAutomatyczne(
    IAutomatAmortyzacjiRepository automaty, ISrodekTrwalyRepository srodki, IRequestHandler<NaliczOdpisyAmortyzacyjne, Result<NaliczenieAmortyzacjiDto>> naliczanie, OdbiorcyPowiadomien odbiorcy,
    INotificationService powiadomienia, IBusinessCalendar kalendarz, IAuditLog audyt, ITranslator translator)
{
    public const string Typ = "amortyzacja-automat";
    private const string Uprawnienie = "srodki-trwale.amortyzacja";

    /// <summary>Zwraca, czy powstał zapis w księdze.</summary>
    public async Task<Result<bool>> RunAsync(CancellationToken cancellationToken)
    {
        if (await automaty.GetAsync(cancellationToken).ConfigureAwait(false) is not { Wlaczony: true } automat)
        {
            return false;
        }

        var poprzedni = MiesiacAmortyzacji.Z(new DateOnly(kalendarz.Today().Year, kalendarz.Today().Month, 1).AddDays(-1));
        var lista = await srodki.DoAmortyzacjiAsync(new DateOnly(poprzedni.Rok, poprzedni.Miesiac, 1), cancellationToken).ConfigureAwait(false);
        if (!lista.Any(s => s.Odpisy.All(o => o.Okres != poprzedni) && s.DoZaksiegowania(poprzedni) is { IsFailure: true } or { Value: not null }))
        {
            return false;
        }

        var osoby = await odbiorcy.ZUprawnieniemAsync(Uprawnienie, cancellationToken).ConfigureAwait(false);
        if (osoby.All(o => o.UserId != automat.ZmienilId))
        {
            await PowiadomAsync("brak_uprawnienia", PoziomPowiadomienia.Ostrzezenie, translator.T("st.automat.brak_uprawnienia")).ConfigureAwait(false);
            return false;
        }

        var wynik = await naliczanie.Handle(new NaliczOdpisyAmortyzacyjne(poprzedni.Rok, poprzedni.Miesiac), cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            await PowiadomAsync(wynik.Error.Code, PoziomPowiadomienia.Ostrzezenie, translator.Translate(wynik.Error)).ConfigureAwait(false);
            return false;
        }

        var w = wynik.Value;
        var pominiete = string.Join("; ", w.Pominiete.Select(p => $"{p.NumerInwentarzowy}: {p.Komunikat}"));
        if (w.WpisKpirId is { } wpis)
        {
            await audyt.AppendAsync(new AuditRecord(AuditActorType.System, null, "amortyzacja.automat", "kpir-wpis", wpis.ToString(), AuditOutcome.Success, null, null, null), cancellationToken).ConfigureAwait(false);
            await PowiadomAsync(
                wpis.ToString("N"), w.Pominiete.Count > 0 ? PoziomPowiadomienia.Ostrzezenie : PoziomPowiadomienia.Info,
                translator.T("st.automat.naliczono", w.Suma.ToString("N2", CultureInfo.GetCultureInfo("pl-PL")), w.Odpisy.Count) + Dopisek(pominiete)).ConfigureAwait(false);
            return true;
        }

        if (pominiete.Length > 0)
        {
            // Ten sam powód zgłaszamy raz, choć automat próbuje codziennie.
            await PowiadomAsync(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(pominiete)))[..16], PoziomPowiadomienia.Ostrzezenie, Dopisek(pominiete).Trim()).ConfigureAwait(false);
        }

        return false;

        string Dopisek(string lista) => lista.Length == 0 ? string.Empty : " " + translator.T("st.automat.pominieto", lista.Length > 600 ? lista[..600] + "…" : lista);

        async Task PowiadomAsync(string klucz, PoziomPowiadomienia poziom, string tresc)
        {
            foreach (var o in osoby)
            {
                await powiadomienia.NotifyAsync(
                    new NotificationRequest(
                        o.UserId, Typ, translator.T("st.automat.tytul", $"{poprzedni.Miesiac:00}/{poprzedni.Rok}"), tresc, $"{Typ}:{poprzedni.Rok}-{poprzedni.Miesiac:00}:{klucz}", poziom, "/srodki-trwale"),
                    cancellationToken).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>Każda firma w osobnym zakresie i transakcji; błąd jednej nie zatrzymuje pozostałych.</summary>
public sealed partial class AmortyzacjaAutomatRunner(IServiceScopeFactory scopes, ILogger<AmortyzacjaAutomatRunner> logger)
{
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> firmy;
        using (var scope = scopes.CreateScope())
        {
            firmy = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        var zapisy = 0;
        foreach (var firma in firmy)
        {
            await using var scope = scopes.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new TenantId(firma), null);
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var wynik = await sp.GetRequiredService<NaliczanieAutomatyczne>().RunAsync(cancellationToken).ConfigureAwait(false);
                await uow.CommitAsync(cancellationToken).ConfigureAwait(false);
                zapisy += wynik is { IsSuccess: true, Value: true } ? 1 : 0;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await uow.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                LogFirma(ex, firma);
            }
        }

        return zapisy;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Automatyczne naliczenie odpisów firmy {TenantId} zakończyło się błędem")]
    private partial void LogFirma(Exception ex, Guid tenantId);
}

internal sealed class AmortyzacjaAutomatJob(AmortyzacjaAutomatRunner runner, IOptions<AmortyzacjaAutomatOptions> options) : IRecurringJob
{
    public string Name => "amortyzacja-automat";

    public string CronExpression => options.Value.Cron;

    public Task ExecuteAsync(CancellationToken cancellationToken) => runner.RunOnceAsync(cancellationToken);
}
