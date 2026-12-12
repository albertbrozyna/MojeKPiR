using MojeKpir.Application.Abstractions.Persistence;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Biuro;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Biuro;

public sealed record CzlonekBiuraDto(Guid UserId, string? Email, string Rola, string Status, IReadOnlyList<Guid> Grupy, DateTimeOffset DolaczonoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => "czlonek-biura";

    string IAuditSubject.ResourceId => UserId.ToString();

    internal static CzlonekBiuraDto Z(CzlonekBiura m, string? email) => new(m.UserId.Value, email, m.Rola.ToString(), m.Status.ToString(), [.. m.Grupy], m.DolaczonoO);
}

public sealed record ZaproszenieBiuraDto(Guid Id, string Email, string Rola, IReadOnlyList<Guid> Grupy, string Status, DateTimeOffset WygasaO) : IAuditSubject
{
    string IAuditSubject.ResourceType => "zaproszenie-biura";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static ZaproszenieBiuraDto Z(ZaproszenieBiura z) => new(z.Id.Value, z.Email, z.Rola.ToString(), [.. z.Grupy], z.Status.ToString(), z.WygasaO);
}

internal static class BiuroRole
{
    public static bool TryParse(string? value, out RolaBiura rola) => Enum.TryParse(value, true, out rola) && Enum.IsDefined(rola);

    /// <summary>Operator może nadawać i ruszać wyłącznie role SŁABSZE od własnej (właściciel — dowolne).</summary>
    public static bool MozeNadac(CzlonekBiura aktor, RolaBiura cel) =>
        aktor.Rola == RolaBiura.Wlasciciel || BiuroUprawnienia.Ranga(cel) > BiuroUprawnienia.Ranga(aktor.Rola);

    public static async Task<bool> GrupyIstnieja(IGrupaBiuraRepository groups, BiuroId biuro, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var existing = (await groups.ListAsync(biuro, ct).ConfigureAwait(false)).Select(g => g.Id.Value).ToHashSet();
        return ids.All(existing.Contains);
    }
}

[RequiresOfficePermission(BiuroUprawnienia.CzlonkowieOdczyt)]
public sealed record ListaCzlonkowBiura(Guid BiuroId) : IQuery<IReadOnlyList<CzlonekBiuraDto>>, IBiuroScoped;

internal sealed class ListaCzlonkowBiuraHandler(ICzlonekBiuraRepository members, IIdentityGateway identity)
    : IRequestHandler<ListaCzlonkowBiura, Result<IReadOnlyList<CzlonekBiuraDto>>>
{
    public async Task<Result<IReadOnlyList<CzlonekBiuraDto>>> Handle(ListaCzlonkowBiura request, CancellationToken cancellationToken)
    {
        var list = await members.ListAsync(new BiuroId(request.BiuroId), cancellationToken).ConfigureAwait(false);
        var emails = await identity.GetEmailsAsync(list.Select(m => m.UserId), cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<CzlonekBiuraDto>>.Success([.. list.Select(m => CzlonekBiuraDto.Z(m, emails.GetValueOrDefault(m.UserId)))]);
    }
}

/// <summary>Zaproszenie operatora e-mailem (operator z uprawnieniem tworzy konta operatorów w ramach swoich uprawnień — nie nada roli równej/wyższej niż własna).</summary>
[RequiresOfficePermission(BiuroUprawnienia.CzlonkowieZarzadzaj)]
public sealed record ZaprosCzlonkaBiura(Guid BiuroId, string Email, string Rola, IReadOnlyList<Guid>? Grupy = null) : ICommand<ZaproszenieBiuraDto>, IBiuroScoped;

public sealed class ZaprosCzlonkaBiuraValidator : AbstractValidator<ZaprosCzlonkaBiura>
{
    public ZaprosCzlonkaBiuraValidator()
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Rola).Must(r => BiuroRole.TryParse(r, out _)).WithMessage("Nieznana rola biura (Wlasciciel, Operator, Asystent).");
        RuleFor(x => x.Grupy).Must(g => g is null || g.Count <= 50).WithMessage("Najwyżej 50 grup.");
    }
}

internal sealed class ZaprosCzlonkaBiuraHandler(
    ICurrentUser user, IBiuroCaller caller, IBiuroRepository offices, IZaproszenieBiuraRepository invitations, IGrupaBiuraRepository groups,
    IEventPublisher publisher, IIdGenerator ids, TimeProvider time, IOptions<Tenancy.Abstractions.TenancyOptions> options)
    : IRequestHandler<ZaprosCzlonkaBiura, Result<ZaproszenieBiuraDto>>
{
    public async Task<Result<ZaproszenieBiuraDto>> Handle(ZaprosCzlonkaBiura request, CancellationToken cancellationToken)
    {
        if (!BiuroRole.TryParse(request.Rola, out var rola))
        {
            return Error.Validation("biuro.rola_nieznana", "Nieznana rola biura.");
        }

        var biuroId = new BiuroId(request.BiuroId);
        if (!BiuroRole.MozeNadac(caller.Member!, rola))
        {
            return BiuroErrors.Eskalacja;
        }

        var grupy = request.Grupy ?? [];
        if (!await BiuroRole.GrupyIstnieja(groups, biuroId, grupy, cancellationToken).ConfigureAwait(false))
        {
            return BiuroErrors.GrupaNieZnaleziona;
        }

        var biuro = await offices.GetAsync(biuroId, cancellationToken).ConfigureAwait(false);
        if (biuro is null)
        {
            return BiuroErrors.NieZnaleziono;
        }

        var token = $"{biuroId.Value:N}.{RefreshTokenSecret.Generate()}";
        var now = time.GetUtcNow();
        var invitation = ZaproszenieBiura.Utworz(
            new ZaproszenieBiuraId(ids.NewId()), biuroId, request.Email, rola, grupy.Select(g => new GrupaBiuraId(g)), RefreshTokenSecret.Hash(token),
            user.UserId!.Value, now, options.Value.InvitationLifetime);
        invitations.Add(invitation);
        publisher.Publish(new ZazadanoWyslaniaEmaila(request.Email.Trim(), BiuroInvitationTemplate.Name_, token, biuro.Nazwa));
        return ZaproszenieBiuraDto.Z(invitation);
    }
}

[RequiresOfficePermission(BiuroUprawnienia.CzlonkowieOdczyt)]
public sealed record ListaZaproszenBiura(Guid BiuroId) : IQuery<IReadOnlyList<ZaproszenieBiuraDto>>, IBiuroScoped;

internal sealed class ListaZaproszenBiuraHandler(IZaproszenieBiuraRepository invitations)
    : IRequestHandler<ListaZaproszenBiura, Result<IReadOnlyList<ZaproszenieBiuraDto>>>
{
    public async Task<Result<IReadOnlyList<ZaproszenieBiuraDto>>> Handle(ListaZaproszenBiura request, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ZaproszenieBiuraDto>>.Success(
            [.. (await invitations.ListAsync(new BiuroId(request.BiuroId), cancellationToken).ConfigureAwait(false)).Select(ZaproszenieBiuraDto.Z)]);
}

[RequiresOfficePermission(BiuroUprawnienia.CzlonkowieZarzadzaj)]
public sealed record AnulujZaproszenieBiura(Guid BiuroId, Guid ZaproszenieId) : ICommand, IBiuroScoped;

internal sealed class AnulujZaproszenieBiuraHandler(IZaproszenieBiuraRepository invitations) : IRequestHandler<AnulujZaproszenieBiura, Result>
{
    public async Task<Result> Handle(AnulujZaproszenieBiura request, CancellationToken cancellationToken)
    {
        var z = await invitations.GetAsync(new BiuroId(request.BiuroId), new ZaproszenieBiuraId(request.ZaproszenieId), cancellationToken).ConfigureAwait(false);
        return z is null ? Error.NotFound("zaproszenie.nie_znaleziono", "Nie znaleziono zaproszenia.") : z.Anuluj();
    }
}

/// <summary>Akceptacja zaproszenia do biura przez zalogowane konto (z MFA) o tym samym, potwierdzonym e-mailu.</summary>
public sealed record AkceptujZaproszenieBiura(string Token) : ICommand<BiuroDto>;

public sealed class AkceptujZaproszenieBiuraValidator : AbstractValidator<AkceptujZaproszenieBiura>
{
    public AkceptujZaproszenieBiuraValidator() => RuleFor(x => x.Token).NotEmpty().MaximumLength(256);
}

internal sealed class AkceptujZaproszenieBiuraHandler(
    ICurrentUser user, IIdentityGateway identity, IBiuroRlsContext rls, IZaproszenieBiuraRepository invitations, ICzlonekBiuraRepository members,
    IBiuroRepository offices, IIdGenerator ids, TimeProvider time, IOptions<Security.StepUp.SecurityOptions> options)
    : IRequestHandler<AkceptujZaproszenieBiura, Result<BiuroDto>>
{
    private static readonly Error NotFound = Error.NotFound("zaproszenie.nie_znaleziono", "Nie znaleziono zaproszenia.");

    public async Task<Result<BiuroDto>> Handle(AkceptujZaproszenieBiura request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        if (BiuroMfa.Wymagaj(user, options.Value) is { } mfa)
        {
            return mfa;
        }

        var hash = RefreshTokenSecret.Hash(request.Token);
        await rls.PresentInvitationHashAsync(hash, cancellationToken).ConfigureAwait(false);
        var invitation = await invitations.GetByTokenHashAsync(hash, cancellationToken).ConfigureAwait(false);
        var account = await identity.GetAccountAsync(userId, cancellationToken).ConfigureAwait(false);
        if (invitation is null || account is null)
        {
            return NotFound;
        }

        var now = time.GetUtcNow();
        var accepted = invitation.Akceptuj(userId, account.Email, account.EmailConfirmed, now);
        if (accepted.IsFailure)
        {
            return accepted.Error;
        }

        if (await members.GetAsync(invitation.BiuroId, userId, cancellationToken).ConfigureAwait(false) is not null)
        {
            return Error.Conflict("biuro.czlonek_juz_jest", "Jesteś już operatorem tego biura.");
        }

        members.Add(CzlonekBiura.Utworz(new CzlonekBiuraId(ids.NewId()), invitation.BiuroId, userId, invitation.Rola, invitation.Grupy.Select(g => new GrupaBiuraId(g)), now));
        var biuro = await offices.GetAsync(invitation.BiuroId, cancellationToken).ConfigureAwait(false);
        return new BiuroDto(invitation.BiuroId.Value, biuro?.Nazwa ?? string.Empty, invitation.Rola.ToString(), biuro?.UtworzonoO ?? now);
    }
}

/// <summary>Zmiana roli, grup i statusu operatora; operator nie nadaje ani nie rusza ról równych/wyższych niż własna, a ostatni właściciel jest chroniony.</summary>
[RequiresOfficePermission(BiuroUprawnienia.CzlonkowieZarzadzaj)]
public sealed record ZmienCzlonkaBiura(Guid BiuroId, Guid UserId, string Rola, IReadOnlyList<Guid>? Grupy, bool Aktywny) : ICommand<CzlonekBiuraDto>, IBiuroScoped;

public sealed class ZmienCzlonkaBiuraValidator : AbstractValidator<ZmienCzlonkaBiura>
{
    public ZmienCzlonkaBiuraValidator()
    {
        RuleFor(x => x.Rola).Must(r => BiuroRole.TryParse(r, out _)).WithMessage("Nieznana rola biura (Wlasciciel, Operator, Asystent).");
        RuleFor(x => x.Grupy).Must(g => g is null || g.Count <= 50).WithMessage("Najwyżej 50 grup.");
    }
}

internal sealed class ZmienCzlonkaBiuraHandler(IBiuroCaller caller, ICzlonekBiuraRepository members, IGrupaBiuraRepository groups)
    : IRequestHandler<ZmienCzlonkaBiura, Result<CzlonekBiuraDto>>
{
    public async Task<Result<CzlonekBiuraDto>> Handle(ZmienCzlonkaBiura request, CancellationToken cancellationToken)
    {
        if (!BiuroRole.TryParse(request.Rola, out var rola))
        {
            return Error.Validation("biuro.rola_nieznana", "Nieznana rola biura.");
        }

        var biuroId = new BiuroId(request.BiuroId);
        var target = await members.GetAsync(biuroId, new UserId(request.UserId), cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            return BiuroErrors.CzlonekNieZnaleziony;
        }

        var actor = caller.Member!;
        var self = target.UserId == actor.UserId;
        if ((!self && !BiuroRole.MozeNadac(actor, target.Rola)) || (!BiuroRole.MozeNadac(actor, rola) && rola != target.Rola))
        {
            return BiuroErrors.Eskalacja;
        }

        var grupy = request.Grupy ?? [.. target.Grupy];
        if (!await BiuroRole.GrupyIstnieja(groups, biuroId, grupy, cancellationToken).ConfigureAwait(false))
        {
            return BiuroErrors.GrupaNieZnaleziona;
        }

        var losesOwner = target is { Rola: RolaBiura.Wlasciciel, JestAktywny: true } && (rola != RolaBiura.Wlasciciel || !request.Aktywny);
        if (losesOwner && await members.CountActiveOwnersAsync(biuroId, cancellationToken).ConfigureAwait(false) <= 1)
        {
            return BiuroErrors.OstatniWlasciciel;
        }

        target.UstawRole(rola);
        target.UstawGrupy(grupy.Select(g => new GrupaBiuraId(g)));
        if (request.Aktywny)
        {
            target.Przywroc();
        }
        else
        {
            target.Zawies();
        }

        return CzlonekBiuraDto.Z(target, null);
    }
}

[RequiresOfficePermission(BiuroUprawnienia.CzlonkowieZarzadzaj)]
public sealed record UsunCzlonkaBiura(Guid BiuroId, Guid UserId) : ICommand, IBiuroScoped;

internal sealed class UsunCzlonkaBiuraHandler(IBiuroCaller caller, ICzlonekBiuraRepository members) : IRequestHandler<UsunCzlonkaBiura, Result>
{
    public async Task<Result> Handle(UsunCzlonkaBiura request, CancellationToken cancellationToken)
    {
        var biuroId = new BiuroId(request.BiuroId);
        var target = await members.GetAsync(biuroId, new UserId(request.UserId), cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            return BiuroErrors.CzlonekNieZnaleziony;
        }

        if (target.UserId != caller.Member!.UserId && !BiuroRole.MozeNadac(caller.Member!, target.Rola))
        {
            return BiuroErrors.Eskalacja;
        }

        if (target is { Rola: RolaBiura.Wlasciciel, JestAktywny: true } && await members.CountActiveOwnersAsync(biuroId, cancellationToken).ConfigureAwait(false) <= 1)
        {
            return BiuroErrors.OstatniWlasciciel;
        }

        members.Remove(target);
        return Result.Success();
    }
}
