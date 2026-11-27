using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Sessions;

internal static class IdentityErrors
{
    public static readonly Error NotAuthenticated = Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");

    public static readonly Error SessionNotFound = Error.NotFound("sesja.nie_znaleziono", "Nie znaleziono sesji.");
}

public sealed record Wyloguj : ICommand;

internal sealed class WylogujHandler(ICurrentUser user, ISesjaRepository sessions, TimeProvider time) : IRequestHandler<Wyloguj, Result>
{
    public async Task<Result> Handle(Wyloguj request, CancellationToken cancellationToken)
    {
        if (user.SessionId is not { } sessionId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var session = await sessions.GetAsync(sessionId, cancellationToken).ConfigureAwait(false);
        session?.Odwolaj(time.GetUtcNow());
        return Result.Success();
    }
}

public sealed record WylogujWszedzie : ICommand;

internal sealed class WylogujWszedzieHandler(ICurrentUser user, ISesjaRepository sessions, TimeProvider time)
    : IRequestHandler<WylogujWszedzie, Result>
{
    public async Task<Result> Handle(WylogujWszedzie request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var now = time.GetUtcNow();
        foreach (var session in await sessions.ListActiveAsync(userId, now, cancellationToken).ConfigureAwait(false))
        {
            session.Odwolaj(now);
        }

        return Result.Success();
    }
}

public sealed record OdwolajSesje(Guid SessionId) : ICommand;

internal sealed class OdwolajSesjeHandler(ICurrentUser user, ISesjaRepository sessions, TimeProvider time) : IRequestHandler<OdwolajSesje, Result>
{
    public async Task<Result> Handle(OdwolajSesje request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var session = await sessions.GetAsync(new SesjaId(request.SessionId), cancellationToken).ConfigureAwait(false);
        if (session is null || session.UserId != userId)
        {
            return IdentityErrors.SessionNotFound;
        }

        session.Odwolaj(time.GetUtcNow());
        return Result.Success();
    }
}

public sealed record NazwijSesje(Guid SessionId, string? Name) : ICommand;

public sealed class NazwijSesjeValidator : AbstractValidator<NazwijSesje>
{
    public NazwijSesjeValidator() => RuleFor(x => x.Name).MaximumLength(SesjaUzytkownika.MaksymalnaDlugoscNazwy);
}

internal sealed class NazwijSesjeHandler(ICurrentUser user, ISesjaRepository sessions) : IRequestHandler<NazwijSesje, Result>
{
    public async Task<Result> Handle(NazwijSesje request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var session = await sessions.GetAsync(new SesjaId(request.SessionId), cancellationToken).ConfigureAwait(false);
        if (session is null || session.UserId != userId)
        {
            return IdentityErrors.SessionNotFound;
        }

        return session.Nazwij(request.Name);
    }
}

public sealed record SesjaDto(Guid Id, string? Name, string Device, string? IpCreated, string? IpLastUsed, DateTimeOffset CreatedAt, DateTimeOffset LastUsedAt, DateTimeOffset ExpiresAt, bool IsCurrent);

public sealed record ListaMoichSesji : IQuery<IReadOnlyList<SesjaDto>>;

internal sealed class ListaMoichSesjiHandler(ICurrentUser user, ISesjaRepository sessions, TimeProvider time)
    : IRequestHandler<ListaMoichSesji, Result<IReadOnlyList<SesjaDto>>>
{
    public async Task<Result<IReadOnlyList<SesjaDto>>> Handle(ListaMoichSesji request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var list = await sessions.ListActiveAsync(userId, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        IReadOnlyList<SesjaDto> dtos = list
            .OrderByDescending(s => s.OstatnioUzyto)
            .Select(s => new SesjaDto(
                s.Id.Value, s.Nazwa, s.Urzadzenie, s.IpUtworzenia, s.IpOstatniegoUzycia, s.UtworzonoO, s.OstatnioUzyto, s.WygasaO, s.Id == user.SessionId))
            .ToList();
        return Result<IReadOnlyList<SesjaDto>>.Success(dtos);
    }
}
