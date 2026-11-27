using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Application.Tenancy;

public static class TenancyEmailTemplates
{
    public const string Invitation = "tenant-invitation";
}

public sealed record ZaproszenieDto(Guid Id, string Email, Guid RolaId, StatusZaproszenia Status, DateTimeOffset WygasaO) : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "zaproszenie";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

[RequiresPermission("czlonkowie.zapros")]
public sealed record ZaprosCzlonka(string Email, Guid RolaId) : ICommand<ZaproszenieDto>, ITenantScoped, Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class ZaprosCzlonkaValidator : AbstractValidator<ZaprosCzlonka>
{
    public ZaprosCzlonkaValidator() => RuleFor(x => x.Email).ValidEmail();
}

internal sealed class ZaprosCzlonkaHandler(
    ITenantContext tenant,
    ICurrentUser user,
    IRolaRepository roles,
    IZaproszenieRepository invitations,
    ITenantRepository tenants,
    ICurrentPermissions permissions,
    IEventPublisher publisher,
    IIdGenerator ids,
    TimeProvider time,
    IOptions<TenancyOptions> options) : IRequestHandler<ZaprosCzlonka, Result<ZaproszenieDto>>
{
    public async Task<Result<ZaproszenieDto>> Handle(ZaprosCzlonka request, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenant();
        var role = await roles.GetAsync(new RolaId(request.RolaId), cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return TenancyErrors.RoleNotFound;
        }

        var actor = (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))!;
        if (!actor.Covers(role.Uprawnienia))
        {
            return TenancyErrors.PermissionEscalation;
        }

        // Token niesie id tenanta (nie jest tajny) — pozwala zaakceptować zaproszenie przed wybraniem firmy; tajna jest część losowa.
        var token = $"{tenantId.Value:N}.{RefreshTokenSecret.Generate()}";
        var now = time.GetUtcNow();
        var invitation = Zaproszenie.Utworz(
            new ZaproszenieId(ids.NewId()), tenantId, request.Email, role.Id, RefreshTokenSecret.Hash(token), user.UserId!.Value, now, options.Value.InvitationLifetime);
        invitations.Add(invitation);

        var firm = await tenants.GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
        publisher.Publish(new ZazadanoWyslaniaEmaila(request.Email.Trim(), TenancyEmailTemplates.Invitation, token, firm?.Nazwa));
        return new ZaproszenieDto(invitation.Id.Value, request.Email.Trim(), role.Id.Value, invitation.Status, invitation.WygasaO);
    }
}

[RequiresPermission("czlonkowie.odczyt")]
[AllowApiKey]
public sealed record ListaZaproszen : IQuery<IReadOnlyList<ZaproszenieDto>>, ITenantScoped;

internal sealed class ListaZaproszenHandler(IZaproszenieRepository invitations) : IRequestHandler<ListaZaproszen, Result<IReadOnlyList<ZaproszenieDto>>>
{
    public async Task<Result<IReadOnlyList<ZaproszenieDto>>> Handle(ListaZaproszen request, CancellationToken cancellationToken)
    {
        var list = await invitations.ListAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ZaproszenieDto> dtos = list.Select(z => new ZaproszenieDto(z.Id.Value, z.Email, z.Rola.Value, z.Status, z.WygasaO)).ToList();
        return Result<IReadOnlyList<ZaproszenieDto>>.Success(dtos);
    }
}

[RequiresPermission("czlonkowie.zapros")]
public sealed record AnulujZaproszenie(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "zaproszenie";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class AnulujZaproszenieHandler(IZaproszenieRepository invitations) : IRequestHandler<AnulujZaproszenie, Result>
{
    public async Task<Result> Handle(AnulujZaproszenie request, CancellationToken cancellationToken)
    {
        var invitation = await invitations.GetAsync(new ZaproszenieId(request.Id), cancellationToken).ConfigureAwait(false);
        return invitation is null ? Error.NotFound("zaproszenie.nie_znaleziono", "Nie znaleziono zaproszenia.") : invitation.Anuluj();
    }
}

public sealed record AkceptujZaproszenie(string Token) : ICommand<FirmaDto>;

public sealed class AkceptujZaproszenieValidator : AbstractValidator<AkceptujZaproszenie>
{
    public AkceptujZaproszenieValidator() => RuleFor(x => x.Token).NotEmpty().MaximumLength(256);
}

internal static class InvitationToken
{
    public static TenantId? TenantOf(string token)
    {
        var dot = token.IndexOf('.', StringComparison.Ordinal);
        return dot == 32 && Guid.TryParseExact(token[..32], "N", out var id) ? new TenantId(id) : null;
    }
}

internal sealed class AkceptujZaproszenieHandler(
    ICurrentUser user,
    ITenantContext tenantContext,
    IIdentityGateway identity,
    IZaproszenieRepository invitations,
    ITenantRepository tenants,
    ICzlonkostwoRepository members,
    IIdGenerator ids,
    TimeProvider time) : IRequestHandler<AkceptujZaproszenie, Result<FirmaDto>>
{
    private static readonly Error NotFound = Error.NotFound("zaproszenie.nie_znaleziono", "Nie znaleziono zaproszenia.");

    public async Task<Result<FirmaDto>> Handle(AkceptujZaproszenie request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        if (InvitationToken.TenantOf(request.Token) is not { } tenantId)
        {
            return NotFound;
        }

        await tenantContext.SwitchAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var invitation = await invitations.GetByTokenHashAsync(RefreshTokenSecret.Hash(request.Token), cancellationToken).ConfigureAwait(false);
        var account = await identity.GetAccountAsync(userId, cancellationToken).ConfigureAwait(false);
        if (invitation is null || account is null)
        {
            return NotFound;
        }

        var now = time.GetUtcNow();
        var accepted = invitation.Akceptuj(account.Email, account.EmailConfirmed, now);
        if (accepted.IsFailure)
        {
            return accepted.Error;
        }

        if (await members.GetAsync(userId, cancellationToken).ConfigureAwait(false) is not null)
        {
            return Error.Conflict("czlonek.juz_jest", "Jesteś już członkiem tej firmy.");
        }

        members.Add(Czlonkostwo.Utworz(new CzlonkostwoId(ids.NewId()), tenantId, userId, invitation.Rola, now));
        var firm = await tenants.GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return new FirmaDto(tenantId.Value, firm?.Nazwa ?? string.Empty);
    }
}

public sealed record OdrzucZaproszenie(string Token) : ICommand;

internal sealed class OdrzucZaproszenieHandler(
    ICurrentUser user, ITenantContext tenantContext, IIdentityGateway identity, IZaproszenieRepository invitations, TimeProvider time)
    : IRequestHandler<OdrzucZaproszenie, Result>
{
    public async Task<Result> Handle(OdrzucZaproszenie request, CancellationToken cancellationToken)
    {
        var notFound = Error.NotFound("zaproszenie.nie_znaleziono", "Nie znaleziono zaproszenia.");
        if (user.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        if (InvitationToken.TenantOf(request.Token) is not { } tenantId)
        {
            return notFound;
        }

        await tenantContext.SwitchAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var invitation = await invitations.GetByTokenHashAsync(RefreshTokenSecret.Hash(request.Token), cancellationToken).ConfigureAwait(false);
        var account = await identity.GetAccountAsync(userId, cancellationToken).ConfigureAwait(false);
        return invitation is null || account is null ? notFound : invitation.Odrzuc(account.Email, time.GetUtcNow());
    }
}
