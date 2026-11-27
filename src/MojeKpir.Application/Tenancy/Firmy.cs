using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Application.Tenancy;

public sealed record FirmaDto(Guid Id, string Nazwa) : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

/// <summary>Tworzy firmę i nadaje twórcy rolę Owner; role systemowe są seedowane z szablonów.</summary>
public sealed record UtworzFirme(string Nazwa) : ICommand<FirmaDto>;

public sealed class UtworzFirmeValidator : AbstractValidator<UtworzFirme>
{
    public UtworzFirmeValidator() => RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(Tenant.MaksymalnaDlugoscNazwy);
}

internal sealed class UtworzFirmeHandler(
    ICurrentUser user,
    ITenantContext tenantContext,
    ITenantRepository tenants,
    ICzlonkostwoRepository members,
    IRolaRepository roles,
    PermissionCatalog catalog,
    IEnumerable<IRoleTemplate> templates,
    IIdGenerator ids,
    TimeProvider time,
    IOptions<TenancyOptions> options) : IRequestHandler<UtworzFirme, Result<FirmaDto>>
{
    public async Task<Result<FirmaDto>> Handle(UtworzFirme request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        if (await members.CountForUserAsync(userId, cancellationToken).ConfigureAwait(false) >= options.Value.MaxFirmsPerUser)
        {
            return Error.BusinessRule("firma.limit_firm", "Osiągnięto limit liczby firm na konto.");
        }

        var now = time.GetUtcNow();
        var tenantId = new TenantId(ids.NewId());
        var tenant = Tenant.Utworz(tenantId, request.Nazwa, userId, now);
        if (tenant.IsFailure)
        {
            return tenant.Error;
        }

        tenants.Add(tenant.Value);
        await tenantContext.SwitchAsync(tenantId, cancellationToken).ConfigureAwait(false);

        Rola? ownerRole = null;
        foreach (var template in templates)
        {
            var role = Rola.Utworz(new RolaId(ids.NewId()), tenantId, template.Nazwa, template.Opis, template.Kod, template.Select(catalog));
            roles.Add(role.Value);
            if (template.Kod == SystemRoles.Owner)
            {
                ownerRole = role.Value;
            }
        }

        members.Add(Czlonkostwo.Utworz(new CzlonkostwoId(ids.NewId()), tenantId, userId, ownerRole!.Id, now));
        return new FirmaDto(tenantId.Value, tenant.Value.Nazwa);
    }
}

public sealed record AccessTokenDto(string AccessToken, DateTimeOffset ExpiresAt, Guid TenantId) : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma";

    string Security.IAuditSubject.ResourceId => TenantId.ToString();
}

/// <summary>Wybór kontekstu firmy: nowy access token z <c>tid</c>, wydawany wyłącznie przy aktywnym członkostwie.</summary>
public sealed record PrzelaczFirme(Guid TenantId) : ICommand<AccessTokenDto>;

internal sealed class PrzelaczFirmeHandler(ICurrentUser user, ITenantRepository tenants, ITokenIssuer tokens, TimeProvider time)
    : IRequestHandler<PrzelaczFirme, Result<AccessTokenDto>>
{
    public async Task<Result<AccessTokenDto>> Handle(PrzelaczFirme request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId || user.SessionId is not { } sessionId)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        var mine = await tenants.ListForUserAsync(userId, cancellationToken).ConfigureAwait(false);
        var firm = mine.FirstOrDefault(f => f.TenantId == request.TenantId);
        if (firm is not { Czlonkostwo: StatusCzlonkostwa.Aktywne, Status: StatusTenanta.Aktywny })
        {
            return TenancyErrors.NoTenant;
        }

        var now = time.GetUtcNow();
        var token = tokens.Issue(userId, sessionId, now, new TenantId(request.TenantId), new TokenAuthContext(user.AuthenticationMethods.ToArray(), user.AuthTime ?? now));
        return new AccessTokenDto(token.Token, token.ExpiresAt, request.TenantId);
    }
}

public sealed record MojeFirmy : IQuery<IReadOnlyList<MojaFirma>>;

internal sealed class MojeFirmyHandler(ICurrentUser user, ITenantRepository tenants) : IRequestHandler<MojeFirmy, Result<IReadOnlyList<MojaFirma>>>
{
    public async Task<Result<IReadOnlyList<MojaFirma>>> Handle(MojeFirmy request, CancellationToken cancellationToken) =>
        user.UserId is not { } userId
            ? Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.")
            : Result<IReadOnlyList<MojaFirma>>.Success(await tenants.ListForUserAsync(userId, cancellationToken).ConfigureAwait(false));
}
