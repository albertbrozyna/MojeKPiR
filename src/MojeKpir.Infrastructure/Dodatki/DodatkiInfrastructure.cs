using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Dodatki;
using MojeKpir.Domain.Dodatki;

namespace MojeKpir.Infrastructure.Dodatki;

public static class DodatkiInfrastructureExtensions
{
    public static IServiceCollection AddDodatkiInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IRekordDodatkuRepository, RekordDodatkuRepository>();
        services.AddScoped<Extensions.Data.IAddonDataStore, MagazynDodatkow>();
        return services;
    }
}

internal sealed class RekordDodatkuConfiguration : IEntityTypeConfiguration<RekordDodatku>
{
    public void Configure(EntityTypeBuilder<RekordDodatku> builder)
    {
        builder.ToTable("dodatki_rekordy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Dodatek).HasMaxLength(RekordDodatku.MaksDodatek);
        builder.Property(x => x.Kolekcja).HasMaxLength(RekordDodatku.MaksKolekcja);
        builder.Property(x => x.Dane).HasColumnType("jsonb");
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Dodatek, x.Kolekcja, x.UtworzonoO }).HasDatabaseName("ix_dodatki_rekordy_kolekcja");
    }
}

internal sealed class RekordDodatkuRepository(Persistence.AppDbContext db) : IRekordDodatkuRepository
{
    public void Add(RekordDodatku rekord) => db.Set<RekordDodatku>().Add(rekord);

    public void Remove(RekordDodatku rekord) => db.Set<RekordDodatku>().Remove(rekord);

    public async Task<RekordDodatku?> GetAsync(string dodatek, string kolekcja, RekordDodatkuId id, CancellationToken cancellationToken) =>
        await db.Set<RekordDodatku>().FirstOrDefaultAsync(r => r.Id == id && r.Dodatek == dodatek && r.Kolekcja == kolekcja, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RekordDodatku>> ListAsync(string dodatek, string kolekcja, int pomin, int ile, CancellationToken cancellationToken) =>
        await db.Set<RekordDodatku>().AsNoTracking()
            .Where(r => r.Dodatek == dodatek && r.Kolekcja == kolekcja)
            .OrderByDescending(r => r.UtworzonoO).ThenByDescending(r => r.Id)
            .Skip(pomin).Take(ile)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
