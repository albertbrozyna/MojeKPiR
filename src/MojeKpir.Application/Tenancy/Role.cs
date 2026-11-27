using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Application.Tenancy;

public sealed record RolaDto(Guid Id, string Nazwa, string? Opis, bool Systemowa, string? KodSzablonu, IReadOnlyCollection<string> Uprawnienia, int LiczbaCzlonkow)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "rola";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal static class RolaMapping
{
    public static RolaDto ToDto(this Rola r, int members = 0) =>
        new(r.Id.Value, r.Nazwa, r.Opis, r.JestSystemowa, r.KodSzablonu, r.Uprawnienia, members);

    /// <summary>Sprawdza kody względem katalogu i uprawnień wykonującego (rola własna ⊆ uprawnienia zmieniającego).</summary>
    public static Result CheckPermissions(IEnumerable<string> codes, PermissionCatalog catalog, EffectivePermissions actor)
    {
        var list = codes.ToList();
        var unknown = list.Where(c => !catalog.Contains(c)).ToArray();
        if (unknown.Length > 0)
        {
            return Error.Validation(
                "validation.failed",
                "Dane wejściowe są niepoprawne.",
                new Dictionary<string, string[]> { ["Uprawnienia"] = [.. unknown.Select(c => $"Nieznane uprawnienie: {c}.")] });
        }

        return actor.Covers(list) ? Result.Success() : TenancyErrors.PermissionEscalation;
    }
}

[RequiresPermission("role.odczyt")]
[AllowApiKey]
public sealed record ListaRol : IQuery<IReadOnlyList<RolaDto>>, ITenantScoped;

internal sealed class ListaRolHandler(IRolaRepository roles, ICzlonkostwoRepository members) : IRequestHandler<ListaRol, Result<IReadOnlyList<RolaDto>>>
{
    public async Task<Result<IReadOnlyList<RolaDto>>> Handle(ListaRol request, CancellationToken cancellationToken)
    {
        var list = await roles.ListAsync(cancellationToken).ConfigureAwait(false);
        var all = await members.ListAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<RolaDto> dtos = list.Select(r => r.ToDto(all.Count(m => m.MaRole(r.Id)))).ToList();
        return Result<IReadOnlyList<RolaDto>>.Success(dtos);
    }
}

[RequiresPermission("role.odczyt")]
[AllowApiKey]
public sealed record PobierzRole(Guid Id) : IQuery<RolaDto>, ITenantScoped;

internal sealed class PobierzRoleHandler(IRolaRepository roles, ICzlonkostwoRepository members) : IRequestHandler<PobierzRole, Result<RolaDto>>
{
    public async Task<Result<RolaDto>> Handle(PobierzRole request, CancellationToken cancellationToken)
    {
        var role = await roles.GetAsync(new RolaId(request.Id), cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return TenancyErrors.RoleNotFound;
        }

        var all = await members.ListAsync(cancellationToken).ConfigureAwait(false);
        return role.ToDto(all.Count(m => m.MaRole(role.Id)));
    }
}

/// <summary>Tworzy rolę własną: pustą, z podanymi uprawnieniami albo jako kopię istniejącej roli (<c>KopiaZ</c>).</summary>
[RequiresPermission("role.utworz")]
public sealed record UtworzRole(string Nazwa, string? Opis, IReadOnlyList<string>? Uprawnienia, Guid? KopiaZ) : ICommand<RolaDto>, ITenantScoped, Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class UtworzRoleValidator : AbstractValidator<UtworzRole>
{
    public UtworzRoleValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(Rola.MaksymalnaDlugoscNazwy);
        RuleFor(x => x.Opis).MaximumLength(500);
        RuleFor(x => x.Uprawnienia).Must(u => u is null || u.Count <= 1000);
    }
}

internal sealed class UtworzRoleHandler(
    ITenantContext tenant, IRolaRepository roles, PermissionCatalog catalog, ICurrentPermissions permissions, IIdGenerator ids)
    : IRequestHandler<UtworzRole, Result<RolaDto>>
{
    public async Task<Result<RolaDto>> Handle(UtworzRole request, CancellationToken cancellationToken)
    {
        var codes = new List<string>(request.Uprawnienia ?? []);
        if (request.KopiaZ is { } source)
        {
            var original = await roles.GetAsync(new RolaId(source), cancellationToken).ConfigureAwait(false);
            if (original is null)
            {
                return TenancyErrors.RoleNotFound;
            }

            codes.AddRange(original.Uprawnienia);
        }

        var actor = (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))!;
        var check = RolaMapping.CheckPermissions(codes, catalog, actor);
        if (check.IsFailure)
        {
            return check.Error;
        }

        if (await roles.NameExistsAsync(request.Nazwa.Trim(), null, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("rola.nazwa_zajeta", "Rola o tej nazwie już istnieje.");
        }

        var created = Rola.Utworz(new RolaId(ids.NewId()), tenant.RequireTenant(), request.Nazwa, request.Opis, null, codes);
        if (created.IsFailure)
        {
            return created.Error;
        }

        roles.Add(created.Value);
        return created.Value.ToDto();
    }
}

[RequiresPermission("role.edytuj")]
public sealed record ZmienRole(Guid Id, string Nazwa, string? Opis) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "rola";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZmienRoleHandler(IRolaRepository roles) : IRequestHandler<ZmienRole, Result>
{
    public async Task<Result> Handle(ZmienRole request, CancellationToken cancellationToken)
    {
        var role = await roles.GetAsync(new RolaId(request.Id), cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return TenancyErrors.RoleNotFound;
        }

        if (await roles.NameExistsAsync(request.Nazwa.Trim(), role.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("rola.nazwa_zajeta", "Rola o tej nazwie już istnieje.");
        }

        return role.ZmienOpis(request.Nazwa, request.Opis);
    }
}

[RequiresPermission("role.usun")]
public sealed record UsunRole(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "rola";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunRoleHandler(IRolaRepository roles, ICzlonkostwoRepository members) : IRequestHandler<UsunRole, Result>
{
    public async Task<Result> Handle(UsunRole request, CancellationToken cancellationToken)
    {
        var role = await roles.GetAsync(new RolaId(request.Id), cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return TenancyErrors.RoleNotFound;
        }

        var allowed = role.MoznaUsunac();
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (await members.AnyWithRoleAsync(role.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("rola.przypisana", "Rola jest przypisana do członków — najpierw ją odbierz.");
        }

        roles.Remove(role);
        return Result.Success();
    }
}

/// <summary>Zamiana całego zbioru uprawnień roli własnej.</summary>
[RequiresPermission("role.edytuj")]
public sealed record PrzypiszUprawnieniaRoli(Guid Id, IReadOnlyList<string> Uprawnienia) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "rola";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PrzypiszUprawnieniaRoliHandler(IRolaRepository roles, PermissionCatalog catalog, ICurrentPermissions permissions)
    : IRequestHandler<PrzypiszUprawnieniaRoli, Result>
{
    public async Task<Result> Handle(PrzypiszUprawnieniaRoli request, CancellationToken cancellationToken)
    {
        var role = await roles.GetAsync(new RolaId(request.Id), cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return TenancyErrors.RoleNotFound;
        }

        var actor = (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))!;
        var check = RolaMapping.CheckPermissions(request.Uprawnienia, catalog, actor);
        return check.IsFailure ? check : role.UstawUprawnienia(request.Uprawnienia);
    }
}

[RequiresPermission("role.edytuj")]
public sealed record DodajUprawnienieRoli(Guid Id, string Kod) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "rola";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class DodajUprawnienieRoliHandler(IRolaRepository roles, PermissionCatalog catalog, ICurrentPermissions permissions)
    : IRequestHandler<DodajUprawnienieRoli, Result>
{
    public async Task<Result> Handle(DodajUprawnienieRoli request, CancellationToken cancellationToken)
    {
        var role = await roles.GetAsync(new RolaId(request.Id), cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return TenancyErrors.RoleNotFound;
        }

        var actor = (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))!;
        var check = RolaMapping.CheckPermissions([request.Kod], catalog, actor);
        return check.IsFailure ? check : role.UstawUprawnienia([.. role.Uprawnienia, request.Kod]);
    }
}

[RequiresPermission("role.edytuj")]
public sealed record OdbierzUprawnienieRoli(Guid Id, string Kod) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "rola";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class OdbierzUprawnienieRoliHandler(IRolaRepository roles) : IRequestHandler<OdbierzUprawnienieRoli, Result>
{
    public async Task<Result> Handle(OdbierzUprawnienieRoli request, CancellationToken cancellationToken)
    {
        var role = await roles.GetAsync(new RolaId(request.Id), cancellationToken).ConfigureAwait(false);
        return role is null
            ? TenancyErrors.RoleNotFound
            : role.UstawUprawnienia(role.Uprawnienia.Where(k => k != request.Kod));
    }
}
