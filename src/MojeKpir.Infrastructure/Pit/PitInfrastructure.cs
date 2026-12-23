using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Pit;
using MojeKpir.Domain.Pit;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Pit;

public static class PitInfrastructureExtensions
{
    public static IServiceCollection AddPitInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IPitRepository, PitRepository>();
        services.AddScoped<IScenariuszPitRepository, ScenariuszPitRepository>();
        return services;
    }
}

internal sealed class ZaliczkaPitConfiguration : IEntityTypeConfiguration<ZaliczkaPit>
{
    public void Configure(EntityTypeBuilder<ZaliczkaPit> builder)
    {
        builder.ToTable("pit_zaliczki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Okres).HasMaxLength(7).IsRequired();
        builder.Property(x => x.Poprzednie).HasPrecision(18, 2);
        builder.Property(x => x.Zaliczka).HasPrecision(18, 2);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(ZaliczkaPit.MaksymalnaDlugoscUzasadnienia);
        builder.Property(x => x.Kwoty).HasColumnType("jsonb").IsRequired().HasConversion(
            v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null), s => JsonSerializer.Deserialize<KwotyPit>(s, (JsonSerializerOptions?)null)!);
        builder.Ignore(x => x.DomainEvents);

        // Równoległe zatwierdzenie tego samego okresu: druga próba dostaje konflikt zamiast drugiej wersji.
        builder.HasIndex(x => new { x.TenantId, x.Okres, x.Wersja }).IsUnique().HasDatabaseName("ux_pit_zaliczki_wersja");
    }
}

internal sealed class WplataPitConfiguration : IEntityTypeConfiguration<WplataPit>
{
    public void Configure(EntityTypeBuilder<WplataPit> builder)
    {
        builder.ToTable("pit_wplaty");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Okres).HasMaxLength(7).IsRequired();
        builder.Property(x => x.Kwota).HasPrecision(18, 2);
        builder.Property(x => x.Opis).HasMaxLength(WplataPit.MaksymalnaDlugoscOpisu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Data, x.Id });
    }
}

internal sealed class OdliczeniePitConfiguration : IEntityTypeConfiguration<OdliczeniePit>
{
    public void Configure(EntityTypeBuilder<OdliczeniePit> builder)
    {
        builder.ToTable("pit_odliczenia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Kwota).HasPrecision(18, 2);
        builder.Property(x => x.Opis).HasMaxLength(WplataPit.MaksymalnaDlugoscOpisu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rok, x.Id });
    }
}

internal sealed class ScenariuszPitConfiguration : IEntityTypeConfiguration<ScenariuszPit>
{
    public void Configure(EntityTypeBuilder<ScenariuszPit> builder)
    {
        builder.ToTable("pit_scenariusze");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(ScenariuszPit.MaksymalnaDlugoscNazwy).IsRequired();
        builder.Property(x => x.Zalozenia).HasColumnType("jsonb").IsRequired().HasConversion(
            v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null), s => JsonSerializer.Deserialize<ZalozeniaSymulacjiPit>(s, (JsonSerializerOptions?)null)!);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.UtworzonoO });
    }
}

internal sealed class ScenariuszPitRepository(AppDbContext db) : IScenariuszPitRepository
{
    public void Add(ScenariuszPit scenariusz) => db.Set<ScenariuszPit>().Add(scenariusz);

    public void Remove(ScenariuszPit scenariusz) => db.Set<ScenariuszPit>().Remove(scenariusz);

    public Task<ScenariuszPit?> GetAsync(ScenariuszPitId id, CancellationToken cancellationToken) => db.Set<ScenariuszPit>().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ScenariuszPit>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<ScenariuszPit>().AsNoTracking().OrderByDescending(s => s.UtworzonoO).ThenBy(s => s.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class PitRepository(AppDbContext db) : IPitRepository
{
    public void Add(ZaliczkaPit zaliczka) => db.Set<ZaliczkaPit>().Add(zaliczka);

    public void Add(WplataPit wplata) => db.Set<WplataPit>().Add(wplata);

    public void Remove(WplataPit wplata) => db.Set<WplataPit>().Remove(wplata);

    public void Add(OdliczeniePit odliczenie) => db.Set<OdliczeniePit>().Add(odliczenie);

    public void Remove(OdliczeniePit odliczenie) => db.Set<OdliczeniePit>().Remove(odliczenie);

    public async Task<IReadOnlyList<ZaliczkaPit>> ZaliczkiAsync(int rok, CancellationToken cancellationToken) =>
        await db.Set<ZaliczkaPit>().AsNoTracking().Where(z => z.Rok == rok).OrderBy(z => z.Okres).ThenBy(z => z.Wersja).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<int?> OstatniRokZaliczekAsync(CancellationToken cancellationToken) => db.Set<ZaliczkaPit>().MaxAsync(z => (int?)z.Rok, cancellationToken);

    public async Task<IReadOnlyList<WplataPit>> WplatyAsync(CancellationToken cancellationToken) =>
        await db.Set<WplataPit>().OrderBy(w => w.Data).ThenBy(w => w.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<OdliczeniePit>> OdliczeniaAsync(CancellationToken cancellationToken) =>
        await db.Set<OdliczeniePit>().OrderBy(o => o.Rok).ThenBy(o => o.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
}
