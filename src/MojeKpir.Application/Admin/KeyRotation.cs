using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Admin;

/// <summary>Rotacja DEK tenanta (lub systemowego, gdy <c>TenantId</c> pusty) — administrator instancji; step-up po 02d.</summary>
[Security.StepUp.RequiresStepUp]
public sealed record RotujDekTenanta(Guid? TenantId) : ICommand<int>;

internal sealed class RotujDekTenantaHandler(ICurrentUser user, IIdentityGateway identity, IDekRotation rotation) : IRequestHandler<RotujDekTenanta, Result<int>>
{
    public async Task<Result<int>> Handle(RotujDekTenanta request, CancellationToken cancellationToken) =>
        await AdminGuard.IsInstanceAdminAsync(user, identity, cancellationToken).ConfigureAwait(false)
            ? await rotation.RotateAsync(request.TenantId is { } t ? new TenantId(t) : null, cancellationToken).ConfigureAwait(false)
            : AdminGuard.Forbidden;
}

/// <summary>
/// Rotacja KEK instancji: nowa wersja w dostawcy kluczy, a klucze DEK owija nią zadanie w tle. <c>RotujDek</c> (podejrzenie wycieku KEK) wymienia też DEK systemowy
/// i wszystkich firm — wtedy to samo zadanie przeszyfruje dane.
/// </summary>
[Security.StepUp.RequiresStepUp]
public sealed record RotujKek(bool RotujDek) : ICommand<int>;

internal sealed class RotujKekHandler(ICurrentUser user, IIdentityGateway identity, IKeyProvider keys, IDekRotation rotation, ITenantRepository tenants)
    : IRequestHandler<RotujKek, Result<int>>
{
    public async Task<Result<int>> Handle(RotujKek request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await AdminGuard.IsInstanceAdminAsync(user, identity, cancellationToken).ConfigureAwait(false))
        {
            return AdminGuard.Forbidden;
        }

        var wersja = keys.Rotate();
        if (request.RotujDek)
        {
            await rotation.RotateAsync(null, cancellationToken).ConfigureAwait(false);
            foreach (var firma in await tenants.ListIdsAsync(cancellationToken).ConfigureAwait(false))
            {
                await rotation.RotateAsync(new TenantId(firma), cancellationToken).ConfigureAwait(false);
            }
        }

        return wersja;
    }
}

/// <summary>Unieważnia klucze instancji (podpis JWT, żetony z e-maili) — podejrzenie wycieku bazy. Pozostałe instancje trzeba potem zrestartować.</summary>
[Security.StepUp.RequiresStepUp]
public sealed record UniewaznijKluczeInstancji : ICommand;

internal sealed class UniewaznijKluczeInstancjiHandler(ICurrentUser user, IIdentityGateway identity, IInstanceKeyRevocation revocation)
    : IRequestHandler<UniewaznijKluczeInstancji, Result>
{
    public async Task<Result> Handle(UniewaznijKluczeInstancji request, CancellationToken cancellationToken)
    {
        if (!await AdminGuard.IsInstanceAdminAsync(user, identity, cancellationToken).ConfigureAwait(false))
        {
            return AdminGuard.Forbidden;
        }

        revocation.RevokeAll();
        return Result.Success();
    }
}
