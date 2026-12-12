using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rodo;

public sealed record StanPodmiotuRodo(bool Istnieje, bool Zanonimizowany);

/// <summary>Dane osobowe w bazie (poziom konta i kontrahenta): eksport, anonimizacja. Implementacja: Infrastructure.</summary>
public interface IRodoStore
{
    /// <summary>Eksport danych konta użytkownika: konto, sesje, członkostwa i wpisy audytu z jego udziałem w jego firmach.</summary>
    Task<DataObject> EksportKontaAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Firmy, w których użytkownik jest jedynym aktywnym właścicielem (blokują usunięcie konta).</summary>
    Task<IReadOnlyList<Guid>> FirmyZJedynymWlascicielemAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Anonimizuje konto (pseudonim zamiast adresu e-mail, brak możliwości logowania), usuwa członkostwa, odwołuje sesje i klucze API użytkownika.</summary>
    Task AnonimizujKontoAsync(Guid userId, DateTimeOffset teraz, CancellationToken cancellationToken);

    Task<StanPodmiotuRodo> StanKontrahentaAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Eksport danych kontrahenta (dane, rachunki jawne, pola własne, załączniki, wpisy audytu o zasobie).</summary>
    Task<DataObject> EksportKontrahentaAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Zastępuje dane osobowe kontrahenta pseudonimem (rekord pozostaje dla integralności dokumentów) i zapisuje znacznik anonimizacji.</summary>
    Task AnonimizujKontrahentaAsync(Guid id, Guid wykonal, DateTimeOffset teraz, CancellationToken cancellationToken);
}

public sealed record DaneOsoboweOdpowiedz(string Typ, Guid PodmiotId, DateTimeOffset WygenerowanoO, object? Dane) : IAuditSubject
{
    string IAuditSubject.ResourceType => Typ;

    string IAuditSubject.ResourceId => PodmiotId.ToString();

    internal static DaneOsoboweOdpowiedz Z(string typ, Guid id, DateTimeOffset teraz, DataObject dane) =>
        new(typ, id, teraz, dane.ToPlain());
}

public sealed record WynikAnonimizacji(string Typ, Guid PodmiotId, DateTimeOffset ZanonimizowanoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => Typ;

    string IAuditSubject.ResourceId => PodmiotId.ToString();
}

internal static class RodoErrors
{
    public static readonly Error KontrahentNieIstnieje = Error.NotFound("rodo.kontrahent_nie_istnieje", "Kontrahent nie istnieje.");
    public static readonly Error JuzZanonimizowany = Error.Conflict("rodo.juz_zanonimizowany", "Dane kontrahenta zostały już zanonimizowane.");
    public static readonly Error RetencjaNieskonfigurowana = Error.BusinessRule("rodo.retencja_nieskonfigurowana", "Kontrahent ma powiązane dokumenty, a okres retencji (Rodo:RetencjaLat) nie jest skonfigurowany — anonimizacja jest odmowna do czasu jego ustawienia.");
    public static readonly Error Niepotwierdzone = Error.Validation("rodo.brak_potwierdzenia", "Operacja wymaga jawnego potwierdzenia.");
    public static readonly Error BrakUzytkownika = Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");

    public static Error RetencjaNieUplynela(DateOnly mozliwaOd) =>
        Error.BusinessRule("rodo.retencja_nie_uplynela", $"Okres przechowywania dokumentów nie upłynął — anonimizacja będzie możliwa od {mozliwaOd:yyyy-MM-dd}.");

    public static Error JedynyWlasciciel(IReadOnlyList<Guid> firmy) =>
        Error.BusinessRule("rodo.jedyny_wlasciciel", $"Konto jest jedynym właścicielem firm ({string.Join(", ", firmy)}) — przekaż własność albo zleć usunięcie firm przed usunięciem konta.");
}

// ---------- Konto użytkownika (art. 15/20 i usunięcie) ----------

/// <summary>Eksport danych osobowych własnego konta w formacie JSON (RODO art. 20). Wymaga świeżego uwierzytelnienia.</summary>
[RequiresStepUp]
public sealed record PobierzMojeDaneOsobowe : IQuery<DaneOsoboweOdpowiedz>;

internal sealed class PobierzMojeDaneOsoboweHandler(ICurrentUser user, IRodoStore store, TimeProvider time)
    : IRequestHandler<PobierzMojeDaneOsobowe, Result<DaneOsoboweOdpowiedz>>
{
    public async Task<Result<DaneOsoboweOdpowiedz>> Handle(PobierzMojeDaneOsobowe request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return RodoErrors.BrakUzytkownika;
        }

        var dane = await store.EksportKontaAsync(userId.Value, cancellationToken).ConfigureAwait(false);
        return DaneOsoboweOdpowiedz.Z("konto", userId.Value, time.GetUtcNow(), dane);
    }
}

/// <summary>
/// Usuwa konto użytkownika przez anonimizację (rekord konta pozostaje jako pseudonim, bo wpisy audytu są append-only): bez możliwości logowania,
/// członkostwa usunięte, sesje i klucze API odwołane. Zablokowane, gdy użytkownik jest jedynym właścicielem jakiejkolwiek firmy.
/// </summary>
[RequiresStepUp]
public sealed record AnonimizujMojeKonto(bool Potwierdzam) : ICommand<WynikAnonimizacji>;

public sealed class AnonimizujMojeKontoValidator : AbstractValidator<AnonimizujMojeKonto>
{
    public AnonimizujMojeKontoValidator() => RuleFor(x => x.Potwierdzam).Equal(true).WithMessage("Potwierdź usunięcie konta.");
}

internal sealed class AnonimizujMojeKontoHandler(ICurrentUser user, IRodoStore store, TimeProvider time)
    : IRequestHandler<AnonimizujMojeKonto, Result<WynikAnonimizacji>>
{
    public async Task<Result<WynikAnonimizacji>> Handle(AnonimizujMojeKonto request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId || user.IsApiKey)
        {
            return RodoErrors.BrakUzytkownika;
        }

        var blokujace = await store.FirmyZJedynymWlascicielemAsync(userId.Value, cancellationToken).ConfigureAwait(false);
        if (blokujace.Count > 0)
        {
            return RodoErrors.JedynyWlasciciel(blokujace);
        }

        var teraz = time.GetUtcNow();
        await store.AnonimizujKontoAsync(userId.Value, teraz, cancellationToken).ConfigureAwait(false);
        return new WynikAnonimizacji("konto", userId.Value, teraz);
    }
}

// ---------- Kontrahent (osoba, której dane dotyczą) ----------

[RequiresPermission("rodo.eksport")]
[RequiresStepUp]
public sealed record PobierzDaneOsoboweKontrahenta(Guid Id) : IQuery<DaneOsoboweOdpowiedz>, ITenantScoped;

internal sealed class PobierzDaneOsoboweKontrahentaHandler(IRodoStore store, TimeProvider time)
    : IRequestHandler<PobierzDaneOsoboweKontrahenta, Result<DaneOsoboweOdpowiedz>>
{
    public async Task<Result<DaneOsoboweOdpowiedz>> Handle(PobierzDaneOsoboweKontrahenta request, CancellationToken cancellationToken)
    {
        var stan = await store.StanKontrahentaAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (!stan.Istnieje)
        {
            return RodoErrors.KontrahentNieIstnieje;
        }

        var dane = await store.EksportKontrahentaAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return DaneOsoboweOdpowiedz.Z("kontrahent", request.Id, time.GetUtcNow(), dane);
    }
}

/// <summary>
/// Anonimizacja kontrahenta zamiast usunięcia (księgowość append-only). Odmowa, gdy któryś moduł zgłasza powiązane dokumenty, a okres retencji
/// (<c>Rodo:RetencjaLat</c>, nie jest zgadywany — V-16) nie upłynął albo nie jest skonfigurowany; odpowiedź zawiera datę, od której anonimizacja będzie możliwa.
/// </summary>
[RequiresPermission("rodo.anonimizuj")]
[RequiresStepUp]
public sealed record AnonimizujKontrahenta(Guid Id) : ICommand<WynikAnonimizacji>, ITenantScoped;

internal sealed class AnonimizujKontrahentaHandler(
    IRodoStore store, IEnumerable<IPodstawaRetencji> zrodlaRetencji, IOptions<RodoOptions> options, ICurrentUser user, TimeProvider time)
    : IRequestHandler<AnonimizujKontrahenta, Result<WynikAnonimizacji>>
{
    public async Task<Result<WynikAnonimizacji>> Handle(AnonimizujKontrahenta request, CancellationToken cancellationToken)
    {
        var stan = await store.StanKontrahentaAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (!stan.Istnieje)
        {
            return RodoErrors.KontrahentNieIstnieje;
        }

        if (stan.Zanonimizowany)
        {
            return RodoErrors.JuzZanonimizowany;
        }

        DateOnly? ostatnia = null;
        foreach (var zrodlo in zrodlaRetencji)
        {
            if (await zrodlo.OstatniaDataAsync("kontrahent", request.Id, cancellationToken).ConfigureAwait(false) is { } data && (ostatnia is null || data > ostatnia))
            {
                ostatnia = data;
            }
        }

        var teraz = time.GetUtcNow();
        if (ostatnia is { } baza)
        {
            if (options.Value.RetencjaLat is not { } lata)
            {
                return RodoErrors.RetencjaNieskonfigurowana;
            }

            var mozliwaOd = baza.AddYears(lata);
            if (DateOnly.FromDateTime(teraz.UtcDateTime) < mozliwaOd)
            {
                return RodoErrors.RetencjaNieUplynela(mozliwaOd);
            }
        }

        await store.AnonimizujKontrahentaAsync(request.Id, user.UserId?.Value ?? Guid.Empty, teraz, cancellationToken).ConfigureAwait(false);
        return new WynikAnonimizacji("kontrahent", request.Id, teraz);
    }
}

// ---------- Usunięcie firmy (Q-09) ----------

public sealed record UsuniecieFirmyOdpowiedz(
    DateTimeOffset ZleconoO, string Tryb, DateOnly? WykonajNieWczesniejNiz, Guid? KopiaId, bool PotwierdzonoPrzejecieObowiazku) : IAuditSubject
{
    string IAuditSubject.ResourceType => "firma";

    string IAuditSubject.ResourceId => string.Empty;
}

/// <summary>
/// Zleca usunięcie firmy (status <c>DoUsuniecia</c>); fizyczne usunięcie robi job po okresie retencji (domyślnie) albo, w trybie
/// <c>PoPotwierdzeniuKopii</c>, po pobraniu kopii i potwierdzeniu przejęcia obowiązku przechowywania. Tryb i retencja są konfiguracją (Q-09, V-16).
/// </summary>
[RequiresPermission("usuniecie-firmy.zarzadzaj")]
[RequiresStepUp]
public sealed record ZlecUsuniecieFirmy(bool Potwierdzam, bool PotwierdzamPrzejecieObowiazku, Guid? KopiaId) : ICommand<UsuniecieFirmyOdpowiedz>, ITenantScoped;

public sealed class ZlecUsuniecieFirmyValidator : AbstractValidator<ZlecUsuniecieFirmy>
{
    public ZlecUsuniecieFirmyValidator() => RuleFor(x => x.Potwierdzam).Equal(true).WithMessage("Potwierdź zlecenie usunięcia firmy.");
}

internal sealed class ZlecUsuniecieFirmyHandler(
    ITenantLifecycleStore lifecycle, IBackupStore backups, ITenantContext tenant, ICurrentUser user, IOptions<BackupOptions> options, TimeProvider time)
    : IRequestHandler<ZlecUsuniecieFirmy, Result<UsuniecieFirmyOdpowiedz>>
{
    public async Task<Result<UsuniecieFirmyOdpowiedz>> Handle(ZlecUsuniecieFirmy request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (user.UserId is not { } userId)
        {
            return RodoErrors.BrakUzytkownika;
        }

        if (await lifecycle.GetAsync(tenantId, cancellationToken).ConfigureAwait(false) is not null)
        {
            return Error.Conflict("firma.usuniecie_juz_zlecone", "Usunięcie tej firmy zostało już zlecone.");
        }

        var tryb = options.Value.Usuwanie.Tryb;
        Guid? kopia = null;
        if (tryb == TrybUsuwaniaFirmy.PoPotwierdzeniuKopii)
        {
            var pobrana = request.KopiaId is { } id ? await backups.GetBackupAsync(id, cancellationToken).ConfigureAwait(false) : null;
            if (!request.PotwierdzamPrzejecieObowiazku || pobrana is not { Status: StatusKopii.Gotowy, PobranoO: not null })
            {
                return Error.BusinessRule(
                    "firma.usuniecie_wymaga_kopii",
                    "W tym trybie usunięcie wymaga pobranej kopii zapasowej (kopiaId) i potwierdzenia przejęcia obowiązku przechowywania ksiąg.");
            }

            kopia = pobrana.Id;
        }

        var teraz = time.GetUtcNow();
        await lifecycle.RequestDeletionAsync(
            new ZlecenieUsunieciaFirmy(tenantId.Value, teraz, userId.Value, tryb, kopia, request.PotwierdzamPrzejecieObowiazku), cancellationToken).ConfigureAwait(false);
        return Odpowiedz(options.Value, tryb, teraz, kopia, request.PotwierdzamPrzejecieObowiazku);
    }

    internal static UsuniecieFirmyOdpowiedz Odpowiedz(BackupOptions options, string tryb, DateTimeOffset zlecono, Guid? kopia, bool potwierdzono) =>
        new(zlecono, tryb, WykonajPo(options, tryb, zlecono), kopia, potwierdzono);

    internal static DateOnly? WykonajPo(BackupOptions options, string tryb, DateTimeOffset zlecono) =>
        tryb == TrybUsuwaniaFirmy.PoOkresieRetencji && options.Usuwanie.RetencjaLat is { } lata ? DateOnly.FromDateTime(zlecono.UtcDateTime).AddYears(lata) : null;
}

[RequiresPermission("usuniecie-firmy.zarzadzaj")]
[RequiresStepUp]
public sealed record AnulujUsuniecieFirmy : ICommand, ITenantScoped;

internal sealed class AnulujUsuniecieFirmyHandler(ITenantLifecycleStore lifecycle, ITenantContext tenant) : IRequestHandler<AnulujUsuniecieFirmy, Result>
{
    public async Task<Result> Handle(AnulujUsuniecieFirmy request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (await lifecycle.GetAsync(tenantId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Error.NotFound("firma.brak_zlecenia_usuniecia", "Usunięcie tej firmy nie zostało zlecone.");
        }

        await lifecycle.CancelDeletionAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}

[RequiresPermission("usuniecie-firmy.zarzadzaj")]
public sealed record PobierzStanUsunieciaFirmy : IQuery<UsuniecieFirmyOdpowiedz>, ITenantScoped;

internal sealed class PobierzStanUsunieciaFirmyHandler(ITenantLifecycleStore lifecycle, ITenantContext tenant, IOptions<BackupOptions> options)
    : IRequestHandler<PobierzStanUsunieciaFirmy, Result<UsuniecieFirmyOdpowiedz>>
{
    public async Task<Result<UsuniecieFirmyOdpowiedz>> Handle(PobierzStanUsunieciaFirmy request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        return await lifecycle.GetAsync(tenantId, cancellationToken).ConfigureAwait(false) is { } z
            ? ZlecUsuniecieFirmyHandler.Odpowiedz(options.Value, z.Tryb, z.ZleconoO, z.PotwierdzonaKopiaId, z.PotwierdzonoPrzejecieObowiazku)
            : Error.NotFound("firma.brak_zlecenia_usuniecia", "Usunięcie tej firmy nie zostało zlecone.");
    }
}

/// <summary>Retencja kopii i usuwanie firm: wygasza kopie po terminie, fizycznie usuwa firmy spełniające warunek trybu (patrz <see cref="BackupOptions.Usuwanie"/>).</summary>
public sealed class RetencjaRunner(IServiceScopeFactory scopes, IOptions<BackupOptions> options, TimeProvider time)
{
    public async Task<(int Wygaszone, int Usuniete)> RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> wszystkie;
        IReadOnlyList<Guid> doUsuniecia;
        using (var scope = scopes.CreateScope())
        {
            var sp = scope.ServiceProvider;
            wszystkie = await sp.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
            doUsuniecia = await sp.GetRequiredService<ITenantLifecycleStore>().ListPendingDeletionAsync(cancellationToken).ConfigureAwait(false);
        }

        var wygaszone = 0;
        foreach (var id in wszystkie.Except(doUsuniecia))
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new(id), null);
            var wygasle = await sp.GetRequiredService<IBackupStore>().ExpireBackupsAsync(time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            var sink = sp.GetRequiredService<IBackupSink>();
            foreach (var kopia in wygasle)
            {
                await sink.DeleteAsync(new(id), "backup", kopia, cancellationToken).ConfigureAwait(false);
                wygaszone++;
            }
        }

        var usuniete = 0;
        foreach (var id in doUsuniecia)
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new(id), null);
            var lifecycle = sp.GetRequiredService<ITenantLifecycleStore>();
            if (await lifecycle.GetAsync(new(id), cancellationToken).ConfigureAwait(false) is not { } zlecenie || !Dojrzale(zlecenie))
            {
                continue;
            }

            var pliki = await lifecycle.ListFileKeysAsync(cancellationToken).ConfigureAwait(false);
            var kopie = await lifecycle.ListBackupIdsAsync(cancellationToken).ConfigureAwait(false);
            await lifecycle.PurgeAsync(new(id), cancellationToken).ConfigureAwait(false);
            var storage = sp.GetRequiredService<Zalaczniki.IFileStorage>();
            foreach (var sha in pliki)
            {
                await storage.DeleteAsync(new Zalaczniki.StorageKey(new(id), sha), cancellationToken).ConfigureAwait(false);
            }

            var sink = sp.GetRequiredService<IBackupSink>();
            foreach (var kopia in kopie)
            {
                await sink.DeleteAsync(new(id), "backup", kopia, cancellationToken).ConfigureAwait(false);
            }

            await sp.GetRequiredService<IAuditLog>().AppendIndependentAsync(
                new AuditRecord(AuditActorType.System, null, "firma.usunieta", "firma", id.ToString(), AuditOutcome.Success, zlecenie.Tryb, null, null),
                null, null, cancellationToken).ConfigureAwait(false);
            usuniete++;
        }

        return (wygaszone, usuniete);
    }

    private bool Dojrzale(ZlecenieUsunieciaFirmy zlecenie) => zlecenie.Tryb switch
    {
        TrybUsuwaniaFirmy.PoPotwierdzeniuKopii => zlecenie.PotwierdzonoPrzejecieObowiazku && zlecenie.PotwierdzonaKopiaId is not null,
        _ => options.Value.Usuwanie.RetencjaLat is { } lata && time.GetUtcNow() >= zlecenie.ZleconoO.AddYears(lata),
    };
}

internal sealed class RetencjaTenantowJob(IServiceScopeFactory scopes, IOptions<BackupOptions> options) : Abstractions.Jobs.IRecurringJob
{
    public string Name => "backup-retencja";

    public string CronExpression => options.Value.RetencjaCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RetencjaRunner>().RunOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}
