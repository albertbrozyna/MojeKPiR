using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Identity.Abstractions;

public interface ISesjaRepository
{
    void Add(SesjaUzytkownika session);

    Task<SesjaUzytkownika?> GetAsync(SesjaId id, CancellationToken cancellationToken);

    Task<SesjaUzytkownika?> GetByCookieHashAsync(string handleHash, CancellationToken cancellationToken);

    Task<SesjaUzytkownika?> GetByRefreshTokenHashAsync(string hash, CancellationToken cancellationToken);

    /// <summary>Aktywne (nieodwołane, niewygasłe) sesje użytkownika wraz z tokenami do odwołania.</summary>
    Task<IReadOnlyList<SesjaUzytkownika>> ListActiveAsync(UserId userId, DateTimeOffset now, CancellationToken cancellationToken);
}
