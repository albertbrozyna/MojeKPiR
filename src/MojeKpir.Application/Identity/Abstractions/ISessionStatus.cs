using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Identity.Abstractions;

/// <summary>Sprawdzenie, czy sesja z access tokenu nadal jest aktywna (odwołanie działa przed wygaśnięciem tokenu).</summary>
public interface ISessionStatus
{
    Task<bool> IsActiveAsync(SesjaId id, DateTimeOffset now, CancellationToken cancellationToken);
}
