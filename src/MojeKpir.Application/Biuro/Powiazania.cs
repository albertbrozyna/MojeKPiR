using MojeKpir.Application.Abstractions.Persistence;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Biuro;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Biuro;

public sealed record DozwolonaRolaDto(Guid RolaId, string Nazwa);

public sealed record PowiazanieDto(
    Guid Id, Guid BiuroId, Guid TenantId, string? BiuroNazwa, string? KlientNazwa, string Status, DateTimeOffset? ZgodaKlientaO, DateTimeOffset? ZgodaBiuraO,
    DateTimeOffset? OdwolanoO, string? OdwolalStrona, IReadOnlyList<DozwolonaRolaDto> DozwoloneRole, DateTimeOffset UtworzonoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => "powiazanie-biura";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static PowiazanieDto Z(PowiazanieBiuroKlient p) => new(
        p.Id.Value, p.BiuroId.Value, p.TenantId.Value, string.IsNullOrEmpty(p.BiuroNazwa) ? null : p.BiuroNazwa, p.KlientNazwa, p.Status.ToString(), p.ZgodaKlientaO, p.ZgodaBiuraO,
        p.OdwolanoO, p.OdwolalStrona?.ToString(), [.. p.DozwoloneRole.Select(r => new DozwolonaRolaDto(r.RolaId, r.Nazwa))], p.UtworzonoO);
}

internal static class PowiazanieErrors
{
    public static readonly Error NieZnaleziono = Error.NotFound("powiazanie.nie_znaleziono", "Nie znaleziono powiązania.");

    public static readonly Error Istnieje = Error.Conflict("powiazanie.istnieje", "Powiązanie z tą stroną już istnieje (oczekujące lub aktywne).");
}

// ---------- Strona BIURA ----------

[RequiresOfficePermission(BiuroUprawnienia.KlienciOdczyt)]
public sealed record ListaPowiazanBiura(Guid BiuroId) : IQuery<IReadOnlyList<PowiazanieDto>>, IBiuroScoped;

internal sealed class ListaPowiazanBiuraHandler(IPowiazanieRepository links) : IRequestHandler<ListaPowiazanBiura, Result<IReadOnlyList<PowiazanieDto>>>
{
    public async Task<Result<IReadOnlyList<PowiazanieDto>>> Handle(ListaPowiazanBiura request, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PowiazanieDto>>.Success(
            [.. (await links.ListByBiuroAsync(new BiuroId(request.BiuroId), cancellationToken).ConfigureAwait(false)).Select(PowiazanieDto.Z)]);
}

/// <summary>Biuro prosi właściciela firmy o dostęp (identyfikator firmy przekazuje klient). Odpowiedź jest taka sama dla istniejącej i nieistniejącej firmy — brak wyroczni.</summary>
[RequiresOfficePermission(BiuroUprawnienia.KlienciPowiazania)]
[RequiresStepUp]
public sealed record ZadajPowiazanie(Guid BiuroId, Guid TenantId) : ICommand<PowiazanieDto>, IBiuroScoped;

public sealed class ZadajPowiazanieValidator : AbstractValidator<ZadajPowiazanie>
{
    public ZadajPowiazanieValidator() => RuleFor(x => x.TenantId).NotEmpty();
}

internal sealed class ZadajPowiazanieHandler(IBiuroRepository offices, IPowiazanieRepository links, ICurrentUser user, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZadajPowiazanie, Result<PowiazanieDto>>
{
    public async Task<Result<PowiazanieDto>> Handle(ZadajPowiazanie request, CancellationToken cancellationToken)
    {
        var biuroId = new BiuroId(request.BiuroId);
        var tenant = new TenantId(request.TenantId);
        var biuro = await offices.GetAsync(biuroId, cancellationToken).ConfigureAwait(false);
        if (biuro is null)
        {
            return BiuroErrors.NieZnaleziono;
        }

        if (await links.FindOpenAsync(biuroId, tenant, cancellationToken).ConfigureAwait(false) is not null)
        {
            return PowiazanieErrors.Istnieje;
        }

        var p = PowiazanieBiuroKlient.Zadaj(new PowiazanieId(ids.NewId()), biuroId, biuro.Nazwa, tenant, user.UserId!.Value, time.GetUtcNow());
        links.Add(p);
        return PowiazanieDto.Z(p);
    }
}

[RequiresOfficePermission(BiuroUprawnienia.KlienciPowiazania)]
[RequiresStepUp]
public sealed record AkceptujZaproszenieKlienta(Guid BiuroId, Guid PowiazanieId) : ICommand<PowiazanieDto>, IBiuroScoped;

internal sealed class AkceptujZaproszenieKlientaHandler(IBiuroRepository offices, IPowiazanieRepository links, TimeProvider time)
    : IRequestHandler<AkceptujZaproszenieKlienta, Result<PowiazanieDto>>
{
    public async Task<Result<PowiazanieDto>> Handle(AkceptujZaproszenieKlienta request, CancellationToken cancellationToken)
    {
        var p = await links.GetAsync(new PowiazanieId(request.PowiazanieId), cancellationToken).ConfigureAwait(false);
        var biuro = await offices.GetAsync(new BiuroId(request.BiuroId), cancellationToken).ConfigureAwait(false);
        if (p is null || biuro is null || p.BiuroId.Value != request.BiuroId)
        {
            return PowiazanieErrors.NieZnaleziono;
        }

        var r = p.AkceptujPrzezBiuro(biuro.Nazwa, time.GetUtcNow());
        return r.IsFailure ? r.Error : PowiazanieDto.Z(p);
    }
}

[RequiresOfficePermission(BiuroUprawnienia.KlienciPowiazania)]
[RequiresStepUp]
public sealed record OdwolajPowiazanieBiura(Guid BiuroId, Guid PowiazanieId) : ICommand<PowiazanieDto>, IBiuroScoped;

internal sealed class OdwolajPowiazanieBiuraHandler(IPowiazanieRepository links, ICurrentUser user, TimeProvider time)
    : IRequestHandler<OdwolajPowiazanieBiura, Result<PowiazanieDto>>
{
    public async Task<Result<PowiazanieDto>> Handle(OdwolajPowiazanieBiura request, CancellationToken cancellationToken)
    {
        var p = await links.GetAsync(new PowiazanieId(request.PowiazanieId), cancellationToken).ConfigureAwait(false);
        if (p is null || p.BiuroId.Value != request.BiuroId)
        {
            return PowiazanieErrors.NieZnaleziono;
        }

        var r = p.Odwolaj(StronaPowiazania.Biuro, user.UserId!.Value, time.GetUtcNow());
        return r.IsFailure ? r.Error : PowiazanieDto.Z(p);
    }
}

// ---------- Strona FIRMY klienta (kontekst tenanta, tylko właściciel) ----------

[RequiresPermission("dostep-biura.odczyt")]
public sealed record ListaPowiazanFirmy : IQuery<IReadOnlyList<PowiazanieDto>>, ITenantScoped;

internal sealed class ListaPowiazanFirmyHandler(IPowiazanieRepository links, ITenantContext tenant) : IRequestHandler<ListaPowiazanFirmy, Result<IReadOnlyList<PowiazanieDto>>>
{
    public async Task<Result<IReadOnlyList<PowiazanieDto>>> Handle(ListaPowiazanFirmy request, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PowiazanieDto>>.Success(
            [.. (await links.ListByTenantAsync(tenant.RequireTenant(), cancellationToken).ConfigureAwait(false)).Select(PowiazanieDto.Z)]);
}

internal static class SufitRol
{
    /// <summary>Role z danymi identyfikatorami muszą istnieć w firmie i nie mogą być rolą właściciela (biuro nigdy nie dostaje pełni władzy nad firmą).</summary>
    public static async Task<Result<List<DozwolonaRola>>> ZbudujAsync(IReadOnlyList<Guid> rolaIds, IRolaRepository roles, CancellationToken ct)
    {
        var all = await roles.ListAsync(ct).ConfigureAwait(false);
        var list = new List<DozwolonaRola>();
        foreach (var id in rolaIds.Distinct())
        {
            var role = all.FirstOrDefault(r => r.Id.Value == id);
            if (role is null)
            {
                return TenancyRoleErrors.NotFound;
            }

            if (role.KodSzablonu == SystemRoles.Owner)
            {
                return Error.Validation("powiazanie.rola_wlasciciela", "Roli właściciela nie można udostępnić biuru.");
            }

            list.Add(new DozwolonaRola(role.Id.Value, role.Nazwa));
        }

        return list;
    }
}

internal static class TenancyRoleErrors
{
    public static readonly Error NotFound = Error.NotFound("rola.nie_znaleziono", "Nie znaleziono roli.");
}

/// <summary>Właściciel firmy zaprasza biuro (podaje „kod biura” = id) i ustala sufit ról; powiązanie aktywuje się po akceptacji przez biuro.</summary>
[RequiresPermission("dostep-biura.zarzadzaj")]
[RequiresStepUp]
public sealed record ZaprosBiuro(Guid BiuroId, IReadOnlyList<Guid> RolaIds) : ICommand<PowiazanieDto>, ITenantScoped;

public sealed class ZaprosBiuroValidator : AbstractValidator<ZaprosBiuro>
{
    public ZaprosBiuroValidator()
    {
        RuleFor(x => x.BiuroId).NotEmpty();
        RuleFor(x => x.RolaIds).NotNull().NotEmpty().Must(l => l is null || l.Count <= PowiazanieBiuroKlient.MaksymalnaLiczbaRol).WithMessage("Wskaż od 1 do 20 ról.");
    }
}

internal sealed class ZaprosBiuroHandler(
    ITenantContext tenant, IPowiazanieRepository links, IRolaRepository roles, ITenantRepository tenants, ICurrentUser user, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZaprosBiuro, Result<PowiazanieDto>>
{
    public async Task<Result<PowiazanieDto>> Handle(ZaprosBiuro request, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenant();
        var biuroId = new BiuroId(request.BiuroId);
        var role = await SufitRol.ZbudujAsync(request.RolaIds, roles, cancellationToken).ConfigureAwait(false);
        if (role.IsFailure)
        {
            return role.Error;
        }

        if (await links.FindOpenAsync(biuroId, tenantId, cancellationToken).ConfigureAwait(false) is not null)
        {
            return PowiazanieErrors.Istnieje;
        }

        var firma = await tenants.GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var p = PowiazanieBiuroKlient.Zapros(new PowiazanieId(ids.NewId()), biuroId, tenantId, firma?.Nazwa ?? string.Empty, user.UserId!.Value, role.Value, time.GetUtcNow());
        if (p.IsFailure)
        {
            return p.Error;
        }

        links.Add(p.Value);
        return PowiazanieDto.Z(p.Value);
    }
}

[RequiresPermission("dostep-biura.zarzadzaj")]
[RequiresStepUp]
public sealed record ZatwierdzPowiazanie(Guid PowiazanieId, IReadOnlyList<Guid> RolaIds) : ICommand<PowiazanieDto>, ITenantScoped;

public sealed class ZatwierdzPowiazanieValidator : AbstractValidator<ZatwierdzPowiazanie>
{
    public ZatwierdzPowiazanieValidator() =>
        RuleFor(x => x.RolaIds).NotNull().NotEmpty().Must(l => l is null || l.Count <= PowiazanieBiuroKlient.MaksymalnaLiczbaRol).WithMessage("Wskaż od 1 do 20 ról.");
}

internal sealed class ZatwierdzPowiazanieHandler(
    ITenantContext tenant, IPowiazanieRepository links, IRolaRepository roles, ITenantRepository tenants, TimeProvider time)
    : IRequestHandler<ZatwierdzPowiazanie, Result<PowiazanieDto>>
{
    public async Task<Result<PowiazanieDto>> Handle(ZatwierdzPowiazanie request, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenant();
        var p = await links.GetAsync(new PowiazanieId(request.PowiazanieId), cancellationToken).ConfigureAwait(false);
        if (p is null || p.TenantId != tenantId)
        {
            return PowiazanieErrors.NieZnaleziono;
        }

        var role = await SufitRol.ZbudujAsync(request.RolaIds, roles, cancellationToken).ConfigureAwait(false);
        if (role.IsFailure)
        {
            return role.Error;
        }

        var firma = await tenants.GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var r = p.ZatwierdzPrzezKlienta(firma?.Nazwa ?? string.Empty, role.Value, time.GetUtcNow());
        return r.IsFailure ? r.Error : PowiazanieDto.Z(p);
    }
}

/// <summary>Zmiana sufitu ról aktywnego powiązania (zawężenie działa natychmiast — efektywne role to część wspólna macierzy i sufitu).</summary>
[RequiresPermission("dostep-biura.zarzadzaj")]
[RequiresStepUp]
public sealed record UstawSufitRolPowiazania(Guid PowiazanieId, IReadOnlyList<Guid> RolaIds) : ICommand<PowiazanieDto>, ITenantScoped;

public sealed class UstawSufitRolPowiazaniaValidator : AbstractValidator<UstawSufitRolPowiazania>
{
    public UstawSufitRolPowiazaniaValidator() =>
        RuleFor(x => x.RolaIds).NotNull().NotEmpty().Must(l => l is null || l.Count <= PowiazanieBiuroKlient.MaksymalnaLiczbaRol).WithMessage("Wskaż od 1 do 20 ról.");
}

internal sealed class UstawSufitRolPowiazaniaHandler(ITenantContext tenant, IPowiazanieRepository links, IRolaRepository roles)
    : IRequestHandler<UstawSufitRolPowiazania, Result<PowiazanieDto>>
{
    public async Task<Result<PowiazanieDto>> Handle(UstawSufitRolPowiazania request, CancellationToken cancellationToken)
    {
        var p = await links.GetAsync(new PowiazanieId(request.PowiazanieId), cancellationToken).ConfigureAwait(false);
        if (p is null || p.TenantId != tenant.RequireTenant())
        {
            return PowiazanieErrors.NieZnaleziono;
        }

        var role = await SufitRol.ZbudujAsync(request.RolaIds, roles, cancellationToken).ConfigureAwait(false);
        if (role.IsFailure)
        {
            return role.Error;
        }

        var r = p.UstawDozwoloneRole(role.Value);
        return r.IsFailure ? r.Error : PowiazanieDto.Z(p);
    }
}

/// <summary>Odwołanie dostępu biura przez właściciela firmy — kończy dostęp wszystkich operatorów natychmiast (także przy aktywnych tokenach).</summary>
[RequiresPermission("dostep-biura.zarzadzaj")]
[RequiresStepUp]
public sealed record OdwolajPowiazanieFirmy(Guid PowiazanieId) : ICommand<PowiazanieDto>, ITenantScoped;

internal sealed class OdwolajPowiazanieFirmyHandler(ITenantContext tenant, IPowiazanieRepository links, ICurrentUser user, TimeProvider time)
    : IRequestHandler<OdwolajPowiazanieFirmy, Result<PowiazanieDto>>
{
    public async Task<Result<PowiazanieDto>> Handle(OdwolajPowiazanieFirmy request, CancellationToken cancellationToken)
    {
        var p = await links.GetAsync(new PowiazanieId(request.PowiazanieId), cancellationToken).ConfigureAwait(false);
        if (p is null || p.TenantId != tenant.RequireTenant())
        {
            return PowiazanieErrors.NieZnaleziono;
        }

        var r = p.Odwolaj(StronaPowiazania.Klient, user.UserId!.Value, time.GetUtcNow());
        return r.IsFailure ? r.Error : PowiazanieDto.Z(p);
    }
}

/// <summary>Dziennik „Dostęp biura”: wpisy audytu firmy, których aktorem jest operator biura (id biura i operatora).</summary>
[RequiresPermission("dostep-biura.odczyt")]
public sealed record DziennikDostepuBiura(long? PrzedSeq = null, int Limit = 50) : IQuery<IReadOnlyList<AuditEntryDto>>, ITenantScoped;

public sealed class DziennikDostepuBiuraValidator : AbstractValidator<DziennikDostepuBiura>
{
    public DziennikDostepuBiuraValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, 200);
}

internal sealed class DziennikDostepuBiuraHandler(IAuditLog audit) : IRequestHandler<DziennikDostepuBiura, Result<IReadOnlyList<AuditEntryDto>>>
{
    public async Task<Result<IReadOnlyList<AuditEntryDto>>> Handle(DziennikDostepuBiura request, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<AuditEntryDto>>.Success(
            await audit.QueryAsync(new AuditQuery(null, null, null, null, null, null, request.PrzedSeq, request.Limit, nameof(AuditActorType.OfficeOperator)), cancellationToken).ConfigureAwait(false));
}
