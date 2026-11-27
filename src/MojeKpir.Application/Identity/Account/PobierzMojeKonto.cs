using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Account;

public sealed record KontoDto(Guid Id, string Email, bool EmailConfirmed, bool IsInstanceAdmin);

public sealed record PobierzMojeKonto : IQuery<KontoDto>;

internal sealed class PobierzMojeKontoHandler(ICurrentUser user, IIdentityGateway gateway) : IRequestHandler<PobierzMojeKonto, Result<KontoDto>>
{
    public async Task<Result<KontoDto>> Handle(PobierzMojeKonto request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var account = await gateway.GetAccountAsync(userId, cancellationToken).ConfigureAwait(false);
        return account is null
            ? Error.NotFound("konto.nie_znaleziono", "Nie znaleziono konta.")
            : new KontoDto(account.UserId.Value, account.Email, account.EmailConfirmed, account.IsInstanceAdmin);
    }
}
