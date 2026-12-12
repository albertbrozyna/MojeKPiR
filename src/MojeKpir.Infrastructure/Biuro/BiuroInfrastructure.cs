using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Biuro;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Biuro;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MojeKpir.Infrastructure.Biuro;

public static class BiuroInfrastructureExtensions
{
    public static IServiceCollection AddBiuroInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IBiuroRepository, BiuroRepository>();
        services.AddScoped<ICzlonekBiuraRepository, CzlonekBiuraRepository>();
        services.AddScoped<IGrupaBiuraRepository, GrupaBiuraRepository>();
        services.AddScoped<IPowiazanieRepository, PowiazanieRepository>();
        services.AddScoped<IDostepKlientaRepository, DostepKlientaRepository>();
        services.AddScoped<IZaproszenieBiuraRepository, ZaproszenieBiuraRepository>();
        services.AddScoped<IBiuroRlsContext, BiuroRlsContext>();
        services.AddScoped<BiuroConnectionInterceptor>();
        services.AddScoped<IDerivedAccessSource, BiuroDerivedAccessSource>();
        return services;
    }
}

/// <summary>
/// Po otwarciu połączenia ustawia <c>app.current_biura</c> = biura, w których bieżący użytkownik jest AKTYWNYM operatorem (z jego własnych wierszy członkostwa —
/// RLS wpuszcza wiersze własne po <c>app.current_user</c>). Polityki tabel biura opierają się wyłącznie na tej zmiennej, nigdy na parametrach żądania.
/// </summary>
internal sealed class BiuroConnectionInterceptor(ITenantContext tenant) : DbConnectionInterceptor
{
    private const string Sql = """
        SELECT set_config('app.current_user', @u, false);
        SELECT set_config('app.current_biura', COALESCE((SELECT string_agg(biuro_id::text, ',') FROM biuro_czlonkowie WHERE user_id = NULLIF(@u, '')::uuid AND status = 'Aktywny'), ''), false);
        """;

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = Build(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        var command = Build(connection);
        await using (command.ConfigureAwait(false))
        {
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private DbCommand Build(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = Sql;
        var u = command.CreateParameter();
        u.ParameterName = "u";
        u.Value = tenant.User?.Value.ToString() ?? string.Empty;
        command.Parameters.Add(u);
        return command;
    }
}

internal sealed class BiuroRlsContext(AppDbContext db) : IBiuroRlsContext
{
    public async Task PresentInvitationHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlAsync($"SELECT set_config('app.biuro_zaproszenie_hash', {tokenHash}, false)", cancellationToken).ConfigureAwait(false);

    public async Task AnnounceNewOfficeAsync(BiuroId biuro, CancellationToken cancellationToken)
    {
        var id = biuro.Value.ToString();
        await db.Database.ExecuteSqlAsync($"SELECT set_config('app.biuro_nowe', {id}, true)", cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class BiuroRepository(AppDbContext db) : IBiuroRepository
{
    public void Add(Domain.Biuro.Biuro biuro) => db.Set<Domain.Biuro.Biuro>().Add(biuro);

    public async Task<Domain.Biuro.Biuro?> GetAsync(BiuroId id, CancellationToken cancellationToken) =>
        await db.Set<Domain.Biuro.Biuro>().FirstOrDefaultAsync(b => b.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Domain.Biuro.Biuro>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<Domain.Biuro.Biuro>().OrderBy(b => b.Nazwa).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> CountCreatedByAsync(UserId user, CancellationToken cancellationToken) =>
        await db.Set<Domain.Biuro.Biuro>().CountAsync(b => b.UtworzonoPrzez == user, cancellationToken).ConfigureAwait(false);
}

internal sealed class CzlonekBiuraRepository(AppDbContext db) : ICzlonekBiuraRepository
{
    public void Add(CzlonekBiura member) => db.Set<CzlonekBiura>().Add(member);

    public void Remove(CzlonekBiura member) => db.Set<CzlonekBiura>().Remove(member);

    public async Task<CzlonekBiura?> GetAsync(BiuroId biuro, UserId user, CancellationToken cancellationToken) =>
        await db.Set<CzlonekBiura>().FirstOrDefaultAsync(m => m.BiuroId == biuro && m.UserId == user, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<CzlonekBiura>> ListAsync(BiuroId biuro, CancellationToken cancellationToken) =>
        await db.Set<CzlonekBiura>().Where(m => m.BiuroId == biuro).OrderBy(m => m.DolaczonoO).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<CzlonekBiura>> ListForUserAsync(UserId user, CancellationToken cancellationToken) =>
        await db.Set<CzlonekBiura>().Where(m => m.UserId == user).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> CountActiveOwnersAsync(BiuroId biuro, CancellationToken cancellationToken) =>
        await db.Set<CzlonekBiura>().CountAsync(m => m.BiuroId == biuro && m.Rola == RolaBiura.Wlasciciel && m.Status == StatusCzlonkaBiura.Aktywny, cancellationToken).ConfigureAwait(false);
}

internal sealed class GrupaBiuraRepository(AppDbContext db) : IGrupaBiuraRepository
{
    public void Add(GrupaBiura grupa) => db.Set<GrupaBiura>().Add(grupa);

    public void Remove(GrupaBiura grupa) => db.Set<GrupaBiura>().Remove(grupa);

    public async Task<GrupaBiura?> GetAsync(BiuroId biuro, GrupaBiuraId id, CancellationToken cancellationToken) =>
        await db.Set<GrupaBiura>().FirstOrDefaultAsync(g => g.BiuroId == biuro && g.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<GrupaBiura>> ListAsync(BiuroId biuro, CancellationToken cancellationToken) =>
        await db.Set<GrupaBiura>().Where(g => g.BiuroId == biuro).OrderBy(g => g.Nazwa).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class PowiazanieRepository(AppDbContext db) : IPowiazanieRepository
{
    public void Add(PowiazanieBiuroKlient powiazanie) => db.Set<PowiazanieBiuroKlient>().Add(powiazanie);

    public async Task<PowiazanieBiuroKlient?> GetAsync(PowiazanieId id, CancellationToken cancellationToken) =>
        await db.Set<PowiazanieBiuroKlient>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PowiazanieBiuroKlient>> ListByBiuroAsync(BiuroId biuro, CancellationToken cancellationToken) =>
        await db.Set<PowiazanieBiuroKlient>().Where(p => p.BiuroId == biuro).OrderByDescending(p => p.UtworzonoO).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PowiazanieBiuroKlient>> ListByTenantAsync(TenantId tenant, CancellationToken cancellationToken) =>
        await db.Set<PowiazanieBiuroKlient>().Where(p => p.TenantId == tenant).OrderByDescending(p => p.UtworzonoO).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<PowiazanieBiuroKlient?> FindOpenAsync(BiuroId biuro, TenantId tenant, CancellationToken cancellationToken) =>
        await db.Set<PowiazanieBiuroKlient>().FirstOrDefaultAsync(p => p.BiuroId == biuro && p.TenantId == tenant && p.Status != StatusPowiazania.Odwolane, cancellationToken).ConfigureAwait(false);
}

internal sealed class DostepKlientaRepository(AppDbContext db) : IDostepKlientaRepository
{
    public void Add(DostepKlienta dostep) => db.Set<DostepKlienta>().Add(dostep);

    public void Remove(DostepKlienta dostep) => db.Set<DostepKlienta>().Remove(dostep);

    public async Task<IReadOnlyList<DostepKlienta>> ListByPowiazanieAsync(PowiazanieId powiazanie, CancellationToken cancellationToken) =>
        await db.Set<DostepKlienta>().Where(d => d.PowiazanieId == powiazanie).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DostepKlienta>> ListByBiuroAsync(BiuroId biuro, CancellationToken cancellationToken) =>
        await db.Set<DostepKlienta>().Where(d => d.BiuroId == biuro).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DostepKlienta>> ListByTenantAsync(TenantId tenant, CancellationToken cancellationToken) =>
        await db.Set<DostepKlienta>().Where(d => d.TenantId == tenant).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class ZaproszenieBiuraRepository(AppDbContext db) : IZaproszenieBiuraRepository
{
    public void Add(ZaproszenieBiura zaproszenie) => db.Set<ZaproszenieBiura>().Add(zaproszenie);

    public async Task<ZaproszenieBiura?> GetByTokenHashAsync(string hash, CancellationToken cancellationToken) =>
        await db.Set<ZaproszenieBiura>().FirstOrDefaultAsync(z => z.TokenHash == hash, cancellationToken).ConfigureAwait(false);

    public async Task<ZaproszenieBiura?> GetAsync(BiuroId biuro, ZaproszenieBiuraId id, CancellationToken cancellationToken) =>
        await db.Set<ZaproszenieBiura>().FirstOrDefaultAsync(z => z.BiuroId == biuro && z.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ZaproszenieBiura>> ListAsync(BiuroId biuro, CancellationToken cancellationToken) =>
        await db.Set<ZaproszenieBiura>().Where(z => z.BiuroId == biuro).OrderByDescending(z => z.UtworzonoO).ToListAsync(cancellationToken).ConfigureAwait(false);
}
