using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Admin;

/// <summary>Metadane wiadomości dead-letter — bez ładunku (może zawierać dane wrażliwe).</summary>
public sealed record DeadLetterDto(Guid Id, string EventType, DateTimeOffset OccurredAt, int Attempts, DateTimeOffset? DeadLetteredAt, string? LastError);

public interface IOutboxAdmin
{
    Task<IReadOnlyList<DeadLetterDto>> ListDeadLettersAsync(int limit, CancellationToken cancellationToken);

    Task<bool> RequeueAsync(Guid id, CancellationToken cancellationToken);
}

internal static class AdminGuard
{
    public static readonly Error Forbidden = Error.Forbidden("admin.wymagany_administrator", "Operacja wymaga administratora instancji.");

    public static async Task<bool> IsInstanceAdminAsync(ICurrentUser user, IIdentityGateway identity, CancellationToken ct) =>
        user.UserId is { } id && (await identity.GetAccountAsync(id, ct).ConfigureAwait(false))?.IsInstanceAdmin == true;
}

/// <summary>Lista wiadomości outboxa w dead-letter (administrator instancji, bez tenanta).</summary>
public sealed record ListaDeadLetterOutbox : IQuery<IReadOnlyList<DeadLetterDto>>;

internal sealed class ListaDeadLetterOutboxHandler(ICurrentUser user, IIdentityGateway identity, IOutboxAdmin outbox)
    : IRequestHandler<ListaDeadLetterOutbox, Result<IReadOnlyList<DeadLetterDto>>>
{
    public async Task<Result<IReadOnlyList<DeadLetterDto>>> Handle(ListaDeadLetterOutbox request, CancellationToken cancellationToken) =>
        await AdminGuard.IsInstanceAdminAsync(user, identity, cancellationToken).ConfigureAwait(false)
            ? Result<IReadOnlyList<DeadLetterDto>>.Success(await outbox.ListDeadLettersAsync(200, cancellationToken).ConfigureAwait(false))
            : AdminGuard.Forbidden;
}

public sealed record PonowWiadomosc(Guid Id) : ICommand;

internal sealed class PonowWiadomoscHandler(ICurrentUser user, IIdentityGateway identity, IOutboxAdmin outbox) : IRequestHandler<PonowWiadomosc, Result>
{
    public async Task<Result> Handle(PonowWiadomosc request, CancellationToken cancellationToken)
    {
        if (!await AdminGuard.IsInstanceAdminAsync(user, identity, cancellationToken).ConfigureAwait(false))
        {
            return AdminGuard.Forbidden;
        }

        return await outbox.RequeueAsync(request.Id, cancellationToken).ConfigureAwait(false)
            ? Result.Success()
            : Error.NotFound("outbox.nie_znaleziono", "Nie znaleziono wiadomości w dead-letter.");
    }
}
