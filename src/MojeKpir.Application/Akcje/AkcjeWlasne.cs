using System.Security.Cryptography;
using FluentValidation;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Akcje;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Akcje;

/// <summary>Dane jednego uruchomienia akcji własnej przekazywane handlerowi typu (np. webhook).</summary>
public sealed record CustomActionInvocation(
    Guid TenantId, Guid ActionId, string ActionCode, Guid InvocationId, string ResourceType, string? ResourceId, Guid? UserId, DateTimeOffset At,
    IReadOnlyDictionary<string, string> Configuration, string? Secret);

/// <summary>Zgłaszany przez handler, gdy błąd jest trwały (np. 4xx) i ponawianie nie ma sensu; uruchomienie jest wtedy odnotowane w audycie jako porażka.</summary>
public sealed class PermanentActionFailureException(string code) : Exception($"Trwały błąd akcji własnej: {code}")
{
    public string Code { get; } = code;
}

/// <summary>
/// Typ akcji własnej (rejestr rozszerzalny: nowy typ = nowa klasa, także w pluginie). Wyjątek z <see cref="ExecuteAsync"/> = ponowienie przez outbox
/// (backoff, dead-letter); <see cref="PermanentActionFailureException"/> = bez ponowień.
/// </summary>
public interface ICustomActionHandler
{
    /// <summary>Kod typu zapisany w akcji własnej (np. <c>webhook</c>); unikalny.</summary>
    string Type { get; }

    string DisplayName { get; }

    /// <summary>Czy typ używa sekretu podpisu (generowanego przy utworzeniu, przechowywanego zaszyfrowanego).</summary>
    bool UsesSecret { get; }

    Result ValidateConfiguration(IReadOnlyDictionary<string, string> configuration);

    Task ExecuteAsync(CustomActionInvocation invocation, CancellationToken cancellationToken);
}

internal sealed class AkcjeWlasneHandlers(IEnumerable<ICustomActionHandler> handlers)
{
    public ICustomActionHandler? Find(string type) => handlers.FirstOrDefault(h => h.Type == type);

    public IReadOnlyList<string> Types => [.. handlers.Select(h => h.Type).Order(StringComparer.Ordinal)];
}

// ---------- Zapytania ----------

[RequiresPermission("akcje.dostosowanie")]
public sealed record ListaAkcjiWlasnych(string? TypZasobu) : IQuery<IReadOnlyList<AkcjaWlasnaDto>>, ITenantScoped;

internal sealed class ListaAkcjiWlasnychHandler(IAkcjaWlasnaRepository repo) : IRequestHandler<ListaAkcjiWlasnych, Result<IReadOnlyList<AkcjaWlasnaDto>>>
{
    public async Task<Result<IReadOnlyList<AkcjaWlasnaDto>>> Handle(ListaAkcjiWlasnych request, CancellationToken cancellationToken) =>
        (await repo.ListAsync(request.TypZasobu, false, cancellationToken).ConfigureAwait(false)).Select(AkcjaWlasnaDto.Z).ToList();
}

[RequiresPermission("akcje.dostosowanie")]
public sealed record PobierzAkcjeWlasna(Guid Id) : IQuery<AkcjaWlasnaDto>, ITenantScoped;

internal sealed class PobierzAkcjeWlasnaHandler(IAkcjaWlasnaRepository repo) : IRequestHandler<PobierzAkcjeWlasna, Result<AkcjaWlasnaDto>>
{
    public async Task<Result<AkcjaWlasnaDto>> Handle(PobierzAkcjeWlasna request, CancellationToken cancellationToken) =>
        await repo.GetAsync(new AkcjaWlasnaId(request.Id), cancellationToken).ConfigureAwait(false) is { } a ? AkcjaWlasnaDto.Z(a) : AkcjeSupport.WlasnaNieIstnieje;
}

// ---------- Komendy ----------

public sealed record AkcjaWlasnaDane(string TypZasobu, string Kod, string Etykieta, string TypHandlera, IReadOnlyDictionary<string, string>? Konfiguracja, bool Wlaczona = true);

[RequiresPermission("akcje.dostosowanie")]
public sealed record UtworzAkcjeWlasna(AkcjaWlasnaDane Dane) : ICommand<AkcjaWlasnaZSekretemDto>, ITenantScoped;

public sealed class UtworzAkcjeWlasnaValidator : AbstractValidator<UtworzAkcjeWlasna>
{
    public UtworzAkcjeWlasnaValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.TypZasobu).NotEmpty().MaximumLength(ReguliAkcji.MaksKod).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Kod).NotEmpty().MaximumLength(ReguliAkcji.MaksKod).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Etykieta).NotEmpty().MaximumLength(ReguliAkcji.MaksEtykieta).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.TypHandlera).NotEmpty().MaximumLength(ReguliAkcji.MaksKod).When(x => x.Dane is not null);
    }
}

internal sealed class UtworzAkcjeWlasnaHandler(
    IAkcjaWlasnaRepository repo, ActionResourceTypes typy, AkcjeWlasneHandlers handlers, IFieldEncryptor encryptor, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UtworzAkcjeWlasna, Result<AkcjaWlasnaZSekretemDto>>
{
    public async Task<Result<AkcjaWlasnaZSekretemDto>> Handle(UtworzAkcjeWlasna request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        if (typy.Find(d.TypZasobu) is null)
        {
            return Error.Validation("akcje.typ_nieznany", "Nieznany typ zasobu.");
        }

        if (handlers.Find(d.TypHandlera) is not { } handler)
        {
            return Error.Validation("akcje.typ_handlera", $"Nieznany typ akcji. Dostępne: {string.Join(", ", handlers.Types)}.");
        }

        var konfiguracja = d.Konfiguracja ?? new Dictionary<string, string>();
        var walidacja = handler.ValidateConfiguration(konfiguracja);
        if (walidacja.IsFailure)
        {
            return walidacja.Error;
        }

        if (await repo.FindByKodAsync(d.Kod, cancellationToken).ConfigureAwait(false) is not null)
        {
            return Error.Conflict("akcje.kod_zajety", "Akcja własna o tym kodzie już istnieje.");
        }

        if ((await repo.ListAsync(null, false, cancellationToken).ConfigureAwait(false)).Count >= AkcjeSupport.MaksAkcjiWlasnych)
        {
            return Error.BusinessRule("akcje.limit_wlasnych", $"Najwyżej {AkcjeSupport.MaksAkcjiWlasnych} akcji własnych.");
        }

        var id = new AkcjaWlasnaId(ids.NewId());
        string? sekret = null;
        string? zaszyfrowany = null;
        if (handler.UsesSecret)
        {
            sekret = AkcjeWlasneSekret.Nowy();
            zaszyfrowany = await encryptor.EncryptAsync(sekret, AkcjeSupport.Kontekst(tenantId, id.Value), cancellationToken).ConfigureAwait(false);
        }

        var nowa = AkcjaWlasna.Utworz(id, tenantId, d.TypZasobu, d.Kod, d.Etykieta, d.TypHandlera, AkcjeSupport.Konfiguracja(konfiguracja), zaszyfrowany, time.GetUtcNow());
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        if (!d.Wlaczona)
        {
            nowa.Value.Zmien(d.TypZasobu, d.Etykieta, d.TypHandlera, AkcjeSupport.Konfiguracja(konfiguracja), false);
        }

        repo.Add(nowa.Value);
        return new AkcjaWlasnaZSekretemDto(AkcjaWlasnaDto.Z(nowa.Value), sekret);
    }
}

[RequiresPermission("akcje.dostosowanie")]
public sealed record ZmienAkcjeWlasna(Guid Id, AkcjaWlasnaDane Dane) : ICommand<AkcjaWlasnaDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "akcja-wlasna";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienAkcjeWlasnaValidator : AbstractValidator<ZmienAkcjeWlasna>
{
    public ZmienAkcjeWlasnaValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.TypZasobu).NotEmpty().MaximumLength(ReguliAkcji.MaksKod).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Etykieta).NotEmpty().MaximumLength(ReguliAkcji.MaksEtykieta).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.TypHandlera).NotEmpty().MaximumLength(ReguliAkcji.MaksKod).When(x => x.Dane is not null);
    }
}

internal sealed class ZmienAkcjeWlasnaHandler(IAkcjaWlasnaRepository repo, ActionResourceTypes typy, AkcjeWlasneHandlers handlers)
    : IRequestHandler<ZmienAkcjeWlasna, Result<AkcjaWlasnaDto>>
{
    public async Task<Result<AkcjaWlasnaDto>> Handle(ZmienAkcjeWlasna request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new AkcjaWlasnaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } a)
        {
            return AkcjeSupport.WlasnaNieIstnieje;
        }

        var d = request.Dane;
        if (!string.Equals(d.Kod, a.Kod, StringComparison.Ordinal))
        {
            return Error.Validation("akcje.kod_niezmienny", "Kodu akcji własnej nie można zmienić (dostosowania odwołują się do kodu).");
        }

        if (typy.Find(d.TypZasobu) is null)
        {
            return Error.Validation("akcje.typ_nieznany", "Nieznany typ zasobu.");
        }

        if (d.TypZasobu != a.TypZasobu)
        {
            return Error.Validation("akcje.typ_zasobu_niezmienny", "Typu zasobu akcji własnej nie można zmienić — utwórz nową akcję.");
        }

        if (d.TypHandlera != a.TypHandlera || handlers.Find(d.TypHandlera) is null)
        {
            return Error.Validation("akcje.typ_handlera", "Typu akcji nie można zmienić (sekret i konfiguracja zależą od typu) — utwórz nową akcję.");
        }

        var konfiguracja = d.Konfiguracja ?? new Dictionary<string, string>();
        var walidacja = handlers.Find(d.TypHandlera)!.ValidateConfiguration(konfiguracja);
        if (walidacja.IsFailure)
        {
            return walidacja.Error;
        }

        var wynik = a.Zmien(d.TypZasobu, d.Etykieta, d.TypHandlera, AkcjeSupport.Konfiguracja(konfiguracja), d.Wlaczona);
        return wynik.IsFailure ? wynik.Error : AkcjaWlasnaDto.Z(a);
    }
}

[RequiresPermission("akcje.dostosowanie")]
public sealed record UsunAkcjeWlasna(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "akcja-wlasna";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunAkcjeWlasnaHandler(IAkcjaWlasnaRepository repo, IDostosowanieAkcjiRepository dostosowania) : IRequestHandler<UsunAkcjeWlasna, Result>
{
    public async Task<Result> Handle(UsunAkcjeWlasna request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new AkcjaWlasnaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } a)
        {
            return AkcjeSupport.WlasnaNieIstnieje;
        }

        foreach (var d in await dostosowania.ListForActionAsync(a.TypZasobu, a.Kod, cancellationToken).ConfigureAwait(false))
        {
            dostosowania.Remove(d);
        }

        a.OznaczUsunieta();
        repo.Remove(a);
        return Result.Success();
    }
}

[RequiresPermission("akcje.dostosowanie")]
public sealed record RotujSekretAkcjiWlasnej(Guid Id) : ICommand<AkcjaWlasnaZSekretemDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "akcja-wlasna";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class RotujSekretAkcjiWlasnejHandler(IAkcjaWlasnaRepository repo, IFieldEncryptor encryptor, ITenantContext tenant)
    : IRequestHandler<RotujSekretAkcjiWlasnej, Result<AkcjaWlasnaZSekretemDto>>
{
    public async Task<Result<AkcjaWlasnaZSekretemDto>> Handle(RotujSekretAkcjiWlasnej request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (await repo.GetAsync(new AkcjaWlasnaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } a)
        {
            return AkcjeSupport.WlasnaNieIstnieje;
        }

        if (a.SekretZaszyfrowany is null)
        {
            return Error.BusinessRule("akcje.bez_sekretu", "Ten typ akcji nie używa sekretu.");
        }

        var sekret = AkcjeWlasneSekret.Nowy();
        a.PodmienSekret(await encryptor.EncryptAsync(sekret, AkcjeSupport.Kontekst(tenantId, a.Id.Value), cancellationToken).ConfigureAwait(false));
        return new AkcjaWlasnaZSekretemDto(AkcjaWlasnaDto.Z(a), sekret);
    }
}

[RequiresPermission("akcje.uruchamianie")]
public sealed record UruchomAkcjeWlasna(Guid Id, string? ZasobId) : ICommand<UruchomienieAkcjiDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "akcja-wlasna";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

public sealed class UruchomAkcjeWlasnaValidator : AbstractValidator<UruchomAkcjeWlasna>
{
    public UruchomAkcjeWlasnaValidator() => RuleFor(x => x.ZasobId).MaximumLength(100).When(x => x.ZasobId is not null);
}

internal sealed class UruchomAkcjeWlasnaHandler(IAkcjaWlasnaRepository repo, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UruchomAkcjeWlasna, Result<UruchomienieAkcjiDto>>
{
    public async Task<Result<UruchomienieAkcjiDto>> Handle(UruchomAkcjeWlasna request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new AkcjaWlasnaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } a)
        {
            return AkcjeSupport.WlasnaNieIstnieje;
        }

        var wywolanie = ids.NewId();
        var wynik = a.Uruchom(wywolanie, request.ZasobId, tenant.User?.Value, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : new UruchomienieAkcjiDto(wywolanie);
    }
}

internal static class AkcjeWlasneSekret
{
    public static string Nowy() => "whsec_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

// ---------- Źródło akcji w katalogu zasobu ----------

/// <summary>Dokłada włączone akcje własne firmy do akcji zasobu; przechodzą ten sam filtr uprawnień (<c>akcje.uruchamianie</c>) co wbudowane.</summary>
internal sealed class AkcjeWlasneDefinitionSource(IAkcjaWlasnaRepository repo, ITenantContext tenant) : IActionDefinitionSource
{
    public async Task<IReadOnlyList<ActionDefinition>> GetAsync(ActionResourceType type, object resource, CancellationToken cancellationToken)
    {
        if (tenant.Current is null)
        {
            return [];
        }

        var zasobId = type.IdOf(resource);
        var query = zasobId is null ? string.Empty : $"?zasobId={Uri.EscapeDataString(zasobId)}";
        return [.. (await repo.ListAsync(type.Code, true, cancellationToken).ConfigureAwait(false))
            .OrderBy(a => a.Kod, StringComparer.Ordinal)
            .Select(a => new ActionDefinition(new ResourceAction(a.Kod, a.Etykieta, "POST", $"/api/v1/akcje/wlasne/{a.Id.Value}/uruchom{query}"), "akcje.uruchamianie"))];
    }
}

// ---------- Wykonanie (outbox) ----------

/// <summary>
/// Obsługa uruchomienia akcji własnej poza żądaniem (outbox): przełącza kontekst na tenanta zdarzenia (RLS), odszyfrowuje sekret, wywołuje handler typu
/// i zapisuje wynik w audycie. Błąd przejściowy = wyjątek (ponowienie z backoffem, potem dead-letter); błąd trwały = wpis w audycie bez ponowień.
/// </summary>
internal sealed partial class AkcjaWlasnaUruchomionaHandler(
    ITenantContext tenant, IAkcjaWlasnaRepository repo, IFieldEncryptor encryptor, AkcjeWlasneHandlers handlers, IAuditLog audit, ILogger<AkcjaWlasnaUruchomionaHandler> logger)
    : IEventHandler<AkcjaWlasnaUruchomiona>
{
    public async Task Handle(AkcjaWlasnaUruchomiona domainEvent, CancellationToken cancellationToken)
    {
        var tenantId = new TenantId(domainEvent.TenantId);
        await tenant.SwitchAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var akcja = await repo.GetAsync(new AkcjaWlasnaId(domainEvent.AkcjaId), cancellationToken).ConfigureAwait(false);
        if (akcja is null || !akcja.Wlaczona || handlers.Find(akcja.TypHandlera) is not { } handler)
        {
            await Raportuj(domainEvent, tenantId, AuditOutcome.Failure, "akcje.wlasna_niedostepna", cancellationToken).ConfigureAwait(false);
            return;
        }

        string? sekret = null;
        if (akcja.SekretZaszyfrowany is not null)
        {
            sekret = await encryptor.DecryptAsync(akcja.SekretZaszyfrowany, AkcjeSupport.Kontekst(tenantId, akcja.Id.Value), cancellationToken).ConfigureAwait(false);
        }

        var wywolanie = new CustomActionInvocation(
            domainEvent.TenantId, akcja.Id.Value, akcja.Kod, domainEvent.WywolanieId, domainEvent.TypZasobu, domainEvent.ZasobId, domainEvent.UzytkownikId,
            DateTimeOffset.FromUnixTimeMilliseconds(domainEvent.KiedyUnixMs), AkcjeSupport.OdczytajKonfiguracje(akcja.Konfiguracja), sekret);
        try
        {
            await handler.ExecuteAsync(wywolanie, cancellationToken).ConfigureAwait(false);
        }
        catch (PermanentActionFailureException ex)
        {
            await Raportuj(domainEvent, tenantId, AuditOutcome.Failure, ex.Code, cancellationToken).ConfigureAwait(false);
            return;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogBlad(ex, domainEvent.AkcjaId, domainEvent.WywolanieId);
            await Raportuj(domainEvent, tenantId, AuditOutcome.Failure, "akcje.blad_przejsciowy", cancellationToken).ConfigureAwait(false);
            throw;
        }

        await Raportuj(domainEvent, tenantId, AuditOutcome.Success, null, cancellationToken).ConfigureAwait(false);
    }

    private Task Raportuj(AkcjaWlasnaUruchomiona e, TenantId tenantId, AuditOutcome outcome, string? code, CancellationToken ct) =>
        audit.AppendIndependentAsync(
            new AuditRecord(AuditActorType.System, e.UzytkownikId, "akcje.wlasna_wykonana", "akcja-wlasna", e.AkcjaId.ToString(), outcome, code,
                null, new Dictionary<string, IReadOnlyDictionary<string, string?>> { ["wywolanie"] = new Dictionary<string, string?> { ["id"] = e.WywolanieId.ToString(), ["zasobId"] = e.ZasobId } }),
            tenantId, e.UzytkownikId, ct);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Błąd wykonania akcji własnej {ActionId} (wywołanie {InvocationId}); zostanie ponowione.")]
    private partial void LogBlad(Exception ex, Guid actionId, Guid invocationId);
}
