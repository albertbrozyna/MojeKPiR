using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Kpir;
using MojeKpir.Domain.Kpir;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Kpir;

public static class SpisyKpirInfrastructureExtensions
{
    public static IServiceCollection AddSpisyKpirInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<ISpisZNaturyRepository, SpisZNaturyRepository>();
        return services;
    }
}

internal sealed class SpisZNaturyConfiguration : IEntityTypeConfiguration<SpisZNatury>
{
    private static readonly ValueConverter<List<PozycjaSpisu>, string> Konwerter = new(
        p => JsonSerializer.Serialize(p, (JsonSerializerOptions?)null),
        s => JsonSerializer.Deserialize<List<PozycjaSpisu>>(s, (JsonSerializerOptions?)null) ?? new List<PozycjaSpisu>());

    private static readonly ValueComparer<List<PozycjaSpisu>> Porownywacz = new(
        (a, b) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(b, (JsonSerializerOptions?)null),
        l => l.Aggregate(0, (h, p) => HashCode.Combine(h, p)),
        l => l.ToList());

    public void Configure(EntityTypeBuilder<SpisZNatury> builder)
    {
        builder.ToTable("kpir_spisy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Przyczyna).HasMaxLength(64);
        builder.Property(x => x.Wlasciciel).HasMaxLength(SpisZNatury.MaksymalnaDlugoscWlasciciela);
        builder.Property(x => x.Uwagi).HasMaxLength(SpisZNatury.MaksymalnaDlugoscUwag);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.WskaznikKosztowUbocznychProc).HasPrecision(5, 2);
        builder.Property(x => x.WartoscPozycji).HasPrecision(15, 2);
        builder.Property(x => x.PomniejszenieArt22p).HasPrecision(15, 2);
        builder.Property(x => x.PomniejszenieNieuregulowane).HasPrecision(15, 2);
        builder.Property(x => x.WartoscSpisu).HasPrecision(15, 2);
        builder.Property<List<PozycjaSpisu>>("_pozycje").HasColumnName("pozycje").HasColumnType("jsonb").HasConversion(Konwerter, Porownywacz).IsRequired();
        builder.Ignore(x => x.Pozycje);
        builder.Ignore(x => x.OstatniaPozycja);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rok, x.DataSpisu });
    }
}

internal sealed class SpisZNaturyRepository(AppDbContext db) : ISpisZNaturyRepository
{
    public void Add(SpisZNatury spis) => db.Set<SpisZNatury>().Add(spis);

    public void Remove(SpisZNatury spis) => db.Set<SpisZNatury>().Remove(spis);

    public async Task<SpisZNatury?> GetAsync(SpisZNaturyId id, CancellationToken cancellationToken) =>
        await db.Set<SpisZNatury>().FirstOrDefaultAsync(s => s.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SpisZNatury>> ListAsync(int rok, CancellationToken cancellationToken) =>
        await db.Set<SpisZNatury>().AsNoTracking().Where(s => s.Rok == rok).OrderBy(s => s.DataSpisu).ThenBy(s => s.UtworzonoO).Take(500)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SpisZNatury>> ZatwierdzoneAsync(int rokOd, int rokDo, CancellationToken cancellationToken) =>
        await db.Set<SpisZNatury>().AsNoTracking().Where(s => s.Status == StatusSpisuZNatury.Zatwierdzony && s.Rok >= rokOd && s.Rok <= rokDo)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
