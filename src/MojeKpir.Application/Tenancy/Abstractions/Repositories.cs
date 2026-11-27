using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Application.Tenancy.Abstractions;

public sealed record MojaFirma(Guid TenantId, string Nazwa, StatusTenanta Status, StatusCzlonkostwa Czlonkostwo);

public interface ITenantRepository
{
    void Add(Tenant tenant);

    Task<Tenant?> GetAsync(TenantId id, CancellationToken cancellationToken);

    /// <summary>Identyfikatory wszystkich tenantów (rejestr systemowy) — dla zadań systemowych.</summary>
    Task<IReadOnlyList<Guid>> ListIdsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<MojaFirma>> ListForUserAsync(UserId userId, CancellationToken cancellationToken);
}

public interface ICzlonkostwoRepository
{
    void Add(Czlonkostwo czlonkostwo);

    void Remove(Czlonkostwo czlonkostwo);

    /// <summary>Członkostwo użytkownika w bieżącym tenancie (filtr + RLS).</summary>
    Task<Czlonkostwo?> GetAsync(UserId userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Czlonkostwo>> ListAsync(CancellationToken cancellationToken);

    Task<int> CountActiveWithRoleAsync(RolaId rola, CancellationToken cancellationToken);

    Task<bool> AnyWithRoleAsync(RolaId rola, CancellationToken cancellationToken);

    /// <summary>Liczba firm, w których użytkownik jest członkiem (limit firm na konto).</summary>
    Task<int> CountForUserAsync(UserId userId, CancellationToken cancellationToken);
}

public interface IRolaRepository
{
    void Add(Rola rola);

    void Remove(Rola rola);

    Task<Rola?> GetAsync(RolaId id, CancellationToken cancellationToken);

    Task<Rola?> GetByTemplateAsync(string kodSzablonu, CancellationToken cancellationToken);

    Task<IReadOnlyList<Rola>> ListAsync(CancellationToken cancellationToken);

    Task<bool> NameExistsAsync(string nazwa, RolaId? except, CancellationToken cancellationToken);
}

public interface IKluczApiRepository
{
    void Add(KluczApi key);

    Task<KluczApi?> GetAsync(KluczApiId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<KluczApi>> ListAsync(CancellationToken cancellationToken);
}

public interface IZaproszenieRepository
{
    void Add(Zaproszenie zaproszenie);

    Task<Zaproszenie?> GetAsync(ZaproszenieId id, CancellationToken cancellationToken);

    Task<Zaproszenie?> GetByTokenHashAsync(string hash, CancellationToken cancellationToken);

    Task<IReadOnlyList<Zaproszenie>> ListAsync(CancellationToken cancellationToken);
}
