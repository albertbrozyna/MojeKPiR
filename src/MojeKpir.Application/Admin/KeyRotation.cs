using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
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
