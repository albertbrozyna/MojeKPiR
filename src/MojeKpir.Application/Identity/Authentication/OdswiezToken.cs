using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Authentication;

/// <summary>Rotacja refresh tokenu; po ponownym użyciu odwołanie sesji musi zostać zapisane mimo porażki.</summary>
[CommitOnFailure]
public sealed record OdswiezToken(string RefreshToken) : ICommand<TokenPair>;

public sealed class OdswiezTokenValidator : AbstractValidator<OdswiezToken>
{
    public OdswiezTokenValidator() => RuleFor(x => x.RefreshToken).Required(256);
}

internal sealed class OdswiezTokenHandler(
    ISesjaRepository sessions,
    SessionIssuer issuer,
    IIdGenerator ids,
    TimeProvider time,
    IClientInfo client,
    IZdarzeniaBezpieczenstwa zdarzenia,
    IOptions<IdentityOptions> options) : IRequestHandler<OdswiezToken, Result<TokenPair>>
{
    public async Task<Result<TokenPair>> Handle(OdswiezToken request, CancellationToken cancellationToken)
    {
        var invalid = Error.Unauthorized("auth.invalid_refresh_token", "Nieprawidłowy lub wygasły token odświeżający.");
        var oldHash = RefreshTokenSecret.Hash(request.RefreshToken);
        var session = await sessions.GetByRefreshTokenHashAsync(oldHash, cancellationToken).ConfigureAwait(false);
        if (session is null)
        {
            return invalid;
        }

        var now = time.GetUtcNow();
        var refresh = RefreshTokenSecret.Generate();
        var rotated = session.Rotuj(
            oldHash, new RefreshTokenId(ids.NewId()), RefreshTokenSecret.Hash(refresh), now, options.Value.RefreshTokenLifetime, client.IpAddress);
        if (rotated.IsFailure && rotated.Error.Code == "auth.refresh_reuse_detected")
        {
            zdarzenia.Zglos(ZdarzenieBezpieczenstwa.TokenUzytyPonownie, rotated.Error.Code, nameof(OdswiezToken), session.UserId.Value);
        }

        return rotated.IsFailure ? invalid : issuer.Pair(session.UserId, session.Id, refresh, now, null, session.Amr, session.AuthTime);
    }
}
