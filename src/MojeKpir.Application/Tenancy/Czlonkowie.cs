using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Application.Tenancy;

public sealed record CzlonekDto(Guid UserId, string? Email, StatusCzlonkostwa Status, IReadOnlyCollection<Guid> RoleIds, DateTimeOffset DolaczonoO);

[RequiresPermission("czlonkowie.odczyt")]
[AllowApiKey]
public sealed record ListaCzlonkow : IQuery<IReadOnlyList<CzlonekDto>>, ITenantScoped;

internal sealed class ListaCzlonkowHandler(ICzlonkostwoRepository members, IIdentityGateway identity)
    : IRequestHandler<ListaCzlonkow, Result<IReadOnlyList<CzlonekDto>>>
{
    public async Task<Result<IReadOnlyList<CzlonekDto>>> Handle(ListaCzlonkow request, CancellationToken cancellationToken)
    {
        var list = await members.ListAsync(cancellationToken).ConfigureAwait(false);
        var emails = await identity.GetEmailsAsync(list.Select(m => m.UserId), cancellationToken).ConfigureAwait(false);
        IReadOnlyList<CzlonekDto> dtos = list
            .Select(m => new CzlonekDto(m.UserId.Value, emails.GetValueOrDefault(m.UserId), m.Status, m.Role, m.DolaczonoO))
            .ToList();
        return Result<IReadOnlyList<CzlonekDto>>.Success(dtos);
    }
}

/// <summary>Zamienia wszystkie role członka; nie wolno nadać roli o uprawnieniach spoza własnych ani osierocić firmy bez właściciela.</summary>
[RequiresPermission("czlonkowie.przypisz-role")]
public sealed record ZmienRoleCzlonka(Guid UserId, IReadOnlyList<Guid> RoleIds) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "czlonek";

    string Security.IAuditSubject.ResourceId => UserId.ToString();
}

public sealed class ZmienRoleCzlonkaValidator : AbstractValidator<ZmienRoleCzlonka>
{
    public ZmienRoleCzlonkaValidator() => RuleFor(x => x.RoleIds).NotEmpty().Must(r => r.Count <= 50);
}

internal sealed class ZmienRoleCzlonkaHandler(
    ICzlonkostwoRepository members, IRolaRepository roles, ICurrentPermissions permissions)
    : IRequestHandler<ZmienRoleCzlonka, Result>
{
    public async Task<Result> Handle(ZmienRoleCzlonka request, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(new UserId(request.UserId), cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return TenancyErrors.MemberNotFound;
        }

        var actor = (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))!;
        var newRoles = new List<Rola>();
        foreach (var id in request.RoleIds.Distinct())
        {
            var role = await roles.GetAsync(new RolaId(id), cancellationToken).ConfigureAwait(false);
            if (role is null)
            {
                return TenancyErrors.RoleNotFound;
            }

            if (!actor.Covers(role.Uprawnienia))
            {
                return TenancyErrors.PermissionEscalation;
            }

            newRoles.Add(role);
        }

        var owner = await roles.GetByTemplateAsync(Permissions.SystemRoles.Owner, cancellationToken).ConfigureAwait(false);
        if (owner is not null && member.MaRole(owner.Id) && newRoles.TrueForAll(r => r.Id != owner.Id)
            && await OwnerGuard.IsLastOwnerAsync(member, roles, members, cancellationToken).ConfigureAwait(false))
        {
            return TenancyErrors.LastOwner;
        }

        member.UstawRole(newRoles.Select(r => r.Id));
        return Result.Success();
    }
}

[RequiresPermission("czlonkowie.przypisz-role")]
public sealed record PrzypiszRoleCzlonkowi(Guid UserId, Guid RolaId) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "czlonek";

    string Security.IAuditSubject.ResourceId => UserId.ToString();
}

internal sealed class PrzypiszRoleCzlonkowiHandler(ICzlonkostwoRepository members, IRolaRepository roles, ICurrentPermissions permissions)
    : IRequestHandler<PrzypiszRoleCzlonkowi, Result>
{
    public async Task<Result> Handle(PrzypiszRoleCzlonkowi request, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(new UserId(request.UserId), cancellationToken).ConfigureAwait(false);
        var role = await roles.GetAsync(new RolaId(request.RolaId), cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return TenancyErrors.MemberNotFound;
        }

        if (role is null)
        {
            return TenancyErrors.RoleNotFound;
        }

        var actor = (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))!;
        return actor.Covers(role.Uprawnienia) ? member.DodajRole(role.Id) : TenancyErrors.PermissionEscalation;
    }
}

[RequiresPermission("czlonkowie.przypisz-role")]
public sealed record OdbierzRoleCzlonkowi(Guid UserId, Guid RolaId) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "czlonek";

    string Security.IAuditSubject.ResourceId => UserId.ToString();
}

internal sealed class OdbierzRoleCzlonkowiHandler(ICzlonkostwoRepository members, IRolaRepository roles)
    : IRequestHandler<OdbierzRoleCzlonkowi, Result>
{
    public async Task<Result> Handle(OdbierzRoleCzlonkowi request, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(new UserId(request.UserId), cancellationToken).ConfigureAwait(false);
        var role = await roles.GetAsync(new RolaId(request.RolaId), cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return TenancyErrors.MemberNotFound;
        }

        if (role is null)
        {
            return TenancyErrors.RoleNotFound;
        }

        if (role.KodSzablonu == Permissions.SystemRoles.Owner && await OwnerGuard.IsLastOwnerAsync(member, roles, members, cancellationToken).ConfigureAwait(false))
        {
            return TenancyErrors.LastOwner;
        }

        return member.OdbierzRole(role.Id);
    }
}

[RequiresPermission("czlonkowie.zarzadzaj")]
public sealed record ZawiesCzlonka(Guid UserId) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "czlonek";

    string Security.IAuditSubject.ResourceId => UserId.ToString();
}

internal sealed class ZawiesCzlonkaHandler(ICzlonkostwoRepository members, IRolaRepository roles) : IRequestHandler<ZawiesCzlonka, Result>
{
    public async Task<Result> Handle(ZawiesCzlonka request, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(new UserId(request.UserId), cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return TenancyErrors.MemberNotFound;
        }

        if (await OwnerGuard.IsLastOwnerAsync(member, roles, members, cancellationToken).ConfigureAwait(false))
        {
            return TenancyErrors.LastOwner;
        }

        member.Zawies();
        return Result.Success();
    }
}

[RequiresPermission("czlonkowie.zarzadzaj")]
public sealed record PrzywrocCzlonka(Guid UserId) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "czlonek";

    string Security.IAuditSubject.ResourceId => UserId.ToString();
}

internal sealed class PrzywrocCzlonkaHandler(ICzlonkostwoRepository members) : IRequestHandler<PrzywrocCzlonka, Result>
{
    public async Task<Result> Handle(PrzywrocCzlonka request, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(new UserId(request.UserId), cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return TenancyErrors.MemberNotFound;
        }

        member.Przywroc();
        return Result.Success();
    }
}

[RequiresPermission("czlonkowie.zarzadzaj")]
public sealed record UsunCzlonka(Guid UserId) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "czlonek";

    string Security.IAuditSubject.ResourceId => UserId.ToString();
}

internal sealed class UsunCzlonkaHandler(ICzlonkostwoRepository members, IRolaRepository roles) : IRequestHandler<UsunCzlonka, Result>
{
    public async Task<Result> Handle(UsunCzlonka request, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(new UserId(request.UserId), cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return TenancyErrors.MemberNotFound;
        }

        if (await OwnerGuard.IsLastOwnerAsync(member, roles, members, cancellationToken).ConfigureAwait(false))
        {
            return TenancyErrors.LastOwner;
        }

        member.OznaczUsuniete();
        members.Remove(member);
        return Result.Success();
    }
}

/// <summary>Opuszczenie firmy przez członka (bez osobnego uprawnienia; ostatni właściciel nie może odejść).</summary>
public sealed record OpuscFirme : ICommand;

internal sealed class OpuscFirmeHandler(ICurrentUser user, ITenantContext tenant, ICzlonkostwoRepository members, IRolaRepository roles)
    : IRequestHandler<OpuscFirme, Result>
{
    public async Task<Result> Handle(OpuscFirme request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId || tenant.Current is null)
        {
            return TenancyErrors.NoTenant;
        }

        var member = await members.GetAsync(userId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return TenancyErrors.NoTenant;
        }

        if (await OwnerGuard.IsLastOwnerAsync(member, roles, members, cancellationToken).ConfigureAwait(false))
        {
            return TenancyErrors.LastOwner;
        }

        member.OznaczUsuniete();
        members.Remove(member);
        return Result.Success();
    }
}
